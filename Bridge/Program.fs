open System
open System.ComponentModel
open System.Diagnostics
open System.IO
open System.Net.Http
open System.Net.Http.Headers
open System.Text
open System.Text.Json
open System.Text.RegularExpressions
open System.Threading
open System.Threading.Tasks
open Chats

type Emulator = { Executable: string; Configuration: string; Qpc: bool }
type Request = Legacy of previous: string * prompt: string | Command of operation: string * chatId: string * argument: string
type ResultFrame = { Status: string; ChatId: string; Recall: string; Lines: string list }

let payload status lines = { Status = status; ChatId = "-"; Recall = ""; Lines = lines }

let promptLimit = 2000

let readRequest path identify =
    use stream = File.OpenRead(path)
    if stream.Length > 4096L then raise (ChatError "Invalid request length.")
    use reader = new StreamReader(stream, Encoding.Latin1, false)
    let line limit =
        let text = reader.ReadLine()
        if isNull text || text.Length > limit || Seq.exists (fun c -> c < ' ' || c > '~') text then
            raise (ChatError $"Invalid request. Use up to {limit} printable characters per line.")
        text.Trim()
    let version = line 240
    identify version
    let request =
        match version with
        | "QLCHAT1" -> Legacy (line 240, line 240)
        | "QLCHAT2" ->
            let operation = line 240
            let chatId = line 240
            let limit =
                match operation with
                | "ask" -> promptLimit
                | "search" -> promptLimit - "/search ".Length
                | _ -> 240
            Command (operation, chatId, line limit)
        | _ -> raise (ChatError "Invalid request. Unrecognized QL Chat protocol.")
    if not (isNull (reader.ReadLine())) then raise (ChatError "Invalid request framing.")
    request

let publish path lines =
    let temporary = path + ".tmp"
    File.WriteAllText(temporary, String.concat "\n" lines + "\n", Encoding.ASCII)
    File.Move(temporary, path)

let tryClaim ready claimed =
    try
        File.Move(ready, claimed)
        true
    with :? IOException -> false

let removeProcessed path =
    try File.Delete(path)
    with :? IOException -> Console.Error.WriteLine($"Could not remove {Path.GetFileName(path)}.")

let monitorStop marker keepAlive (turn: CancellationTokenSource) (doneToken: CancellationToken) = task {
    let timer = Stopwatch.StartNew()
    try
        while not turn.IsCancellationRequested && not doneToken.IsCancellationRequested do
            if File.Exists(marker) then turn.Cancel()
            else
                if timer.Elapsed >= TimeSpan.FromSeconds(20) then
                    keepAlive ()
                    timer.Restart()
                do! Task.Delay(120, doneToken)
    with :? OperationCanceledException when doneToken.IsCancellationRequested -> ()
}

let generate providerName (ask: (string -> unit) -> Message list -> string -> CancellationToken -> Task<Responses.Result>)
             (timeLimit: TimeSpan) stop (shutdown: CancellationToken) context prompt emit = task {
    use turn = CancellationTokenSource.CreateLinkedTokenSource(shutdown)
    use monitorDone = new CancellationTokenSource()
    turn.CancelAfter(timeLimit)
    let monitor =
        match stop with
        | Some (marker, keepAlive) -> monitorStop marker keepAlive turn monitorDone.Token :> Task
        | None -> Task.CompletedTask
    let! status, notice, parts = task {
        try
            turn.Token.ThrowIfCancellationRequested()
            let! result = ask emit context prompt turn.Token
            if result.Completed then return "OK", "", result.WebParts
            else return "INCOMPLETE", $"{providerName} ended the reply before completing it.", result.WebParts
        with
        | :? OperationCanceledException when shutdown.IsCancellationRequested ->
            return "STOPPED", "", []
        | :? OperationCanceledException ->
            if stop |> Option.exists (fst >> File.Exists) then return "STOPPED", "Reply stopped.", []
            else return "INCOMPLETE", $"{providerName} timed out.", []
        | ChatError message -> return "ERROR", message, []
        | :? HttpRequestException -> return "ERROR", $"Could not connect to {providerName} from Windows.", []
        | :? JsonException -> return "ERROR", $"{providerName} returned an unreadable stream.", []
        | :? IOException -> return "ERROR", "The reply stream was interrupted.", []
    }
    monitorDone.Cancel()
    do! monitor
    shutdown.ThrowIfCancellationRequested()
    return status, notice, parts
}

let runPrompt (store: Store) providerName ask search timeLimit marker (shutdown: CancellationToken) chatId prompt publishLines = task {
    if prompt = "" then raise (ChatError "Enter a prompt first.")
    let chat = if chatId = "-" then store.New(prompt) else store.Load(chatId)
    let answer = StringBuilder()
    let mutable displayed = 0
    let emit (delta: string) =
        answer.Append(delta) |> ignore
        // Keep the last line provisional as later text can change where it wraps.
        if displayed < 119 then
            let lines = wrap (answer.ToString()) |> Seq.truncate 120 |> Seq.toArray
            let stable = lines.Length - 1
            if stable > displayed then
                publishLines (lines[displayed .. stable - 1] |> Array.toList)
                displayed <- stable

    let! status, notice, parts =
        let file = if search then None else chat.Attachment
        let basicProgram = if search then None else chat.BasicProgram
        generate providerName (ask file basicProgram) timeLimit (Some (marker, fun () -> publishLines [])) shutdown (turnMessages chat.Turns) prompt emit
    let answerText, matchingSources =
        if search then
            let rendered, matched = Citations.format (sources chat) parts
            if List.isEmpty matched then
                if status = "OK" then raise (ChatError "The search returned no usable web citations. Try a more specific query.")
                "", []
            else rendered, matched
        else answer.ToString(), []
    if status = "OK" && String.IsNullOrWhiteSpace(answerText) then
        raise (ChatError $"{providerName} returned no displayable text.")
    let lines = wrap answerText |> Seq.truncate 121 |> Seq.toList
    let rest =
        if lines.Length > 120 then List.take 119 lines @ [ "[Display limit reached.]" ]
        elif answerText = "" then []
        else lines
    let tail = List.skip (min displayed rest.Length) rest
    let finalStatus = if status = "ERROR" && answerText <> "" then "INCOMPLETE" else status
    let noticeLines = if notice = "" then [] else wrap ("[" + notice + "]") |> Seq.toList
    let sourceHint = if List.isEmpty matchingSources then [] else [ ""; "Use /sources to choose a link, or /source NUMBER." ]
    let replyStatus =
        if finalStatus = "OK" && not search && BasicMemory.proposesLoad answerText then "BASIC-PROPOSAL"
        else finalStatus
    let result = payload replyStatus (tail @ noticeLines @ sourceHint)
    if finalStatus = "OK" || finalStatus = "STOPPED" || answerText <> "" then
        let turn =
            { Prompt = prompt; Answer = answerText; Status = finalStatus; Search = search
              Sources = if List.isEmpty matchingSources then None else Some matchingSources }
        let updated = { chat with Turns = chat.Turns @ [ turn ] }
        store.Save(updated)
        return { result with ChatId = updated.Id; Recall = prompt }
    else return result
}

let openInBrowser (uri: Uri) =
    try
        use browser = Process.Start(ProcessStartInfo(uri.AbsoluteUri, UseShellExecute = true))
        ()
    with :? Win32Exception ->
        raise (ChatError "Windows could not open the source in your default browser.")

let displayLabel width text =
    let label = displayText text
    if label.Length > width then label.Substring(0, width - 3) + "..." else label

let selectPage (argument: string) count =
    let pageSize = 12
    let pages = (count + pageSize - 1) / pageSize
    let page =
        match Int32.TryParse(argument) with
        | true, n when n >= 1 && n <= pages -> n
        | _ -> raise (ChatError $"Enter a page from 1 to {pages}.")
    let start = (page - 1) * pageSize
    page, pages, start, min (count - 1) (start + pageSize - 1)

let chatCommand (store: Store) (inbox: Attachments.Inbox) (memory: BasicMemory.Exchange) openUrl operation chatId argument =
    let chatSources () =
        if chatId = "-" then raise (ChatError "This chat has no web sources. Use /search QUESTION first.")
        sources (store.Load(chatId))
    let attach file isBasicSnapshot message =
        let chat = if chatId = "-" then store.New(file.Name) else store.Load(chatId)
        let basicProgram = if isBasicSnapshot then Some file else chat.BasicProgram
        store.Save({ chat with Attachment = Some file; BasicProgram = basicProgram })
        { Status = "ATTACHED"; ChatId = chat.Id; Recall = displayLabel 65 file.Name; Lines = [ message ] }
    match operation with
    | "list" ->
        let chats = store.List() |> List.toArray
        let perPage = 12
        let pages = max 1 ((chats.Length + perPage - 1) / perPage)
        let page =
            if argument = "" then 1
            else
                match Int32.TryParse argument with
                | true, n when n >= 1 && n <= pages -> n
                | _ -> raise (ChatError $"Enter a page from 1 to {pages}.")
        let start = (page - 1) * perPage
        let entries =
            chats[start .. min (chats.Length - 1) (start + perPage - 1)]
            |> Array.map (fun chat -> $"{chat.Id}  {chat.Title}")
            |> Array.toList
        let instructions = if chats.Length = 0 then "No saved chats yet." else "Type /open followed by a chat ID."
        payload "LIST" ([ $"Saved chats ({page}/{pages})"; instructions; "" ] @ entries)
    | "open" | "open-with-file" ->
        let chat = store.Load(argument)
        let lines =
            chat.Turns |> Seq.collect (fun turn -> Seq.append (wrap (turnText turn)) [ "" ])
            |> Seq.rev |> Seq.truncate 238 |> Seq.rev |> Seq.toList
        let attachment =
            if operation = "open-with-file" then
                [ chat.Attachment |> Option.map (fun file -> displayLabel 65 file.Name) |> Option.defaultValue "" ]
            else []
        { Status = "OPEN"; ChatId = chat.Id; Recall = lastPrompt chat; Lines = attachment @ [ chat.Title; "" ] @ lines }
    | "rename" ->
        if argument.Length < 1 || argument.Length > 55 then
            raise (ChatError "Use /rename followed by a title of 1 to 55 characters.")
        let chat = store.Load(chatId)
        store.Save({ chat with Title = argument })
        payload "NOTICE" [ "Chat renamed." ]
    | "archive" ->
        store.Archive(store.Load(chatId))
        payload "CLOSED" [ "Chat moved to the archive." ]
    | "export" ->
        let name = store.Export(store.Load(chatId))
        payload "NOTICE" [ "Saved in the Windows chat exports folder."; name ]
    | "files" ->
        let values = inbox.List()
        inbox.SetChoices([])
        if values.Length = 0 then
            let message = $"Copy a text file, log, or BASIC listing to {inbox.Folder} and try /attach again."
            payload "NOTICE" (wrap message |> Seq.toList)
        else
            let page, pages, first, last = selectPage argument values.Length
            let items = [ for index in first .. last -> index + 1, values[index] ]
            inbox.SetChoices(items)
            let rows = items |> List.map (fun (number, name) -> displayLabel 72 $"[{number}] {name}")
            payload "FILES" (string page :: string pages :: rows)
    | "attach" ->
        let file =
            match Int32.TryParse(argument) with
            | true, number when number > 0 -> inbox.Select(number)
            | _ -> raise (ChatError "Open /attach and select a file from the list.")
        attach file false "File attached. Type a question about it."
    | "basic-save" ->
        let token, lines = memory.PrepareSave(argument)
        { Status = "BASIC"; ChatId = "-"; Recall = token; Lines = lines }
    | "basic-attach" -> attach (memory.Capture()) true "SuperBASIC snapshot attached. Ask about the program."
    | "basic-load" | "basic-load-file" ->
        if chatId = "-" then raise (ChatError "Open a chat with a BASIC reply or attachment first.")
        let token, lines = memory.PrepareLoad(store.Load(chatId), (operation = "basic-load-file"), argument)
        { Status = "BASIC"; ChatId = "-"; Recall = token; Lines = lines }
    | "basic-check-backup" ->
        memory.CheckBackup(store.Load(chatId), argument)
        payload "BASIC-CHECK-OK" []
    | "basic-verify" ->
        let chat = store.Load(chatId)
        let readBack = memory.VerifyLoad(chat.Id, argument)
        store.Save({ chat with BasicProgram = readBack })
        match readBack with
        | Some _ -> payload "NOTICE" [ "Loaded into SuperBASIC. Ask for an edit to this program." ]
        | None -> payload "NOTICE" [ "The program differs from the preview. Check it before running."
                                     "Use /savebasic to refresh the working listing." ]
    | "detach" ->
        if chatId <> "-" then
            let chat = store.Load(chatId)
            if Option.isSome chat.Attachment || Option.isSome chat.BasicProgram then
                store.Save({ chat with Attachment = None; BasicProgram = None })
        payload "DETACHED" [ "Cleared the attachment and working program from this chat." ]
    | "sources" ->
        let values = chatSources () |> List.toArray
        if values.Length = 0 then payload "NOTICE" [ "This chat has no web sources. Use /search QUESTION first." ]
        else
            let page, pages, first, last = selectPage argument values.Length
            let rows =
                values[first .. last]
                |> Array.map (fun source ->
                    let host = Citations.webUri source.Url |> Option.map _.IdnHost |> Option.defaultValue ""
                    let title = Regex.Replace(source.Title, @"\s+", " ")
                    displayLabel 72 $"[{source.Number}] {host} - {title}")
                |> Array.toList
            payload "SOURCES" (string page :: string pages :: rows)
    | "source" ->
        let number =
            match Int32.TryParse(argument) with
            | true, n when n > 0 -> n
            | _ -> raise (ChatError "Type /source followed by a citation number.")
        match chatSources () |> List.tryFind (fun source -> source.Number = number) with
        | Some source ->
            match Citations.webUri source.Url with
            | Some uri ->
                openUrl uri
                payload "NOTICE" [ $"Opened source [{number}] in your Windows browser." ]
            | None -> raise (ChatError "This citation has no valid web address.")
        | None -> raise (ChatError "That citation is not in this chat. Type /sources to see the list.")
    | _ -> raise (ChatError "Unknown chat command.")

let errorMessage error =
    match error with
    | ChatError message -> message
    | :? JsonException -> "A saved chat file could not be read."
    | :? IOException | :? UnauthorizedAccessException -> "Windows could not read or write the chat files."
    | _ -> raise error

let watch (folder: string) storage provider defaultModel ask openUrl (cancellation: CancellationToken) = task {
    let store = Store(storage)
    let inbox = Attachments.Inbox(Path.TrimEndingDirectorySeparator(folder) + "-attachments")
    let memory = BasicMemory.Exchange(folder)
    let preferences = Path.Combine(storage, "preferences.json")
    let mutable selection = Models.read preferences
    let free = provider = Responses.OpenRouterFree
    let name = Responses.providerName provider
    let activeModel () : Models.Selection =
        if free then { Model = Responses.freeModel; Effort = "auto" }
        else Models.effective defaultModel selection
    let readyName = Regex(@"\Aqcrdy([0-9]{15})\z", RegexOptions.IgnoreCase)
    let mutable legacy = None
    while true do
        cancellation.ThrowIfCancellationRequested()
        for ready in Directory.EnumerateFiles(folder, "qcrdy*") do
            cancellation.ThrowIfCancellationRequested()
            let name = readyName.Match(Path.GetFileName(ready))
            if name.Success then
                let id = name.Groups[1].Value
                let mailbox prefix = Path.Combine(folder, prefix + id)
                let marker, request, claimed = mailbox "qcstop", mailbox "qcreq", mailbox "qcwork"
                if tryClaim ready claimed then
                    let frameLock = obj ()
                    let mutable part = 0
                    let send lines = lock frameLock (fun () ->
                        let next = part + 1
                        publish (mailbox "qcpart" + string next) lines
                        part <- next)
                    let mutable isLegacy = true
                    try
                        let! result = task {
                            try
                                let parsed = readRequest request (fun version -> isLegacy <- version <> "QLCHAT2")
                                if DateTime.UtcNow - File.GetLastWriteTimeUtc(claimed) > TimeSpan.FromSeconds(90) then
                                    raise (ChatError "Request expired. Please send it again.")
                                match parsed with
                                | Command (("ask" | "search") as operation, chatId, argument) ->
                                    let active = activeModel ()
                                    let search = operation = "search"
                                    let timeLimit = Models.timeLimit active
                                    let timeLimit = if search || free then max timeLimit (TimeSpan.FromSeconds(120)) else timeLimit
                                    Console.WriteLine($"Model for {id}: {active.Model} ({active.Effort})")
                                    return! runPrompt store name (ask active search) search timeLimit marker cancellation chatId argument
                                                       (fun lines -> send ("DATA" :: lines))
                                | Command (("model" | "effort"), _, _) when free ->
                                    return payload "NOTICE" [ "OpenRouter Free selects a free model for each request."; "Model  openrouter/free"; "Effort  auto" ]
                                | Command (("model" | "effort") as operation, _, argument) ->
                                    let changed, lines = Models.command defaultModel selection operation argument
                                    match changed with
                                    | Some value ->
                                        Models.save preferences value
                                        selection <- value
                                    | None -> ()
                                    return payload "NOTICE" lines
                                | Command (operation, chatId, argument) ->
                                    return chatCommand store inbox memory openUrl operation chatId argument
                                | Legacy (previous, prompt) ->
                                    if prompt = "" then raise (ChatError "Enter a prompt first.")
                                    let context =
                                        match previous, legacy with
                                        | "-", _ -> []
                                        | prior, Some (last, messages) when prior = last -> messages
                                        | _ -> raise (ChatError "Chat context is unavailable. Type /new to start again.")
                                    let answer = StringBuilder()
                                    let active = activeModel ()
                                    let! status, notice, _ =
                                        generate name (ask active false None None) (TimeSpan.FromSeconds(65)) None cancellation context prompt
                                                 (fun delta -> answer.Append(delta) |> ignore)
                                    let response = answer.ToString()
                                    if status = "OK" && response <> "" then
                                        let messages = context @ [ { role = "user"; content = prompt }; { role = "assistant"; content = response } ]
                                        legacy <- Some (id, List.skip (max 0 (messages.Length - 16)) messages)
                                        let lines = wrap response |> Seq.truncate 121 |> Seq.toList
                                        let shown = if lines.Length > 120 then List.take 119 lines @ [ "[Display limit reached.]" ] else lines
                                        return payload "OK" shown
                                    else
                                        return payload "ERROR" (wrap (if notice = "" then $"{name} returned no text." else notice) |> Seq.toList)
                            with error -> return payload "ERROR" (errorMessage error |> wrap |> Seq.toList)
                        }
                        if isLegacy then publish (mailbox "qcres") (result.Status :: result.Lines)
                        else send (result.Status :: result.ChatId :: result.Recall :: result.Lines)
                        Console.WriteLine($"{id} {result.Status}")
                    with :? IOException as error ->
                        Console.Error.WriteLine($"Reply file unavailable for {id}. {error.Message}")
                    removeProcessed request
                    removeProcessed claimed
                    removeProcessed marker
        do! Task.Delay(350, cancellation)
}

let runWithEmulator settings (shutdown: CancellationTokenSource) run = task {
    let start = ProcessStartInfo(Path.GetFullPath(settings.Executable), UseShellExecute = false)
    let configuration = Path.GetFullPath(settings.Configuration)
    start.WorkingDirectory <- Path.GetDirectoryName(start.FileName)
    if settings.Qpc then
        QpcKeyboard.tryPrepareImage start.WorkingDirectory (Path.GetDirectoryName(configuration))
        |> Option.iter (fun image ->
            start.ArgumentList.Add("-os")
            start.ArgumentList.Add(image))
        start.ArgumentList.Add("-ini")
    start.ArgumentList.Add(configuration)
    start.Environment.Remove("OPENAI_API_KEY") |> ignore
    start.Environment.Remove("OPENROUTER_API_KEY") |> ignore
    use emulator = Process.Start(start)
    let emulatorExit = emulator.WaitForExitAsync()
    let bridge = run shutdown.Token
    let! finished = Task.WhenAny(emulatorExit, bridge :> Task)
    if Object.ReferenceEquals(finished, emulatorExit) then
        shutdown.Cancel()
    do! bridge
}

let parseArguments args =
    match Array.toList args with
    | folder :: options ->
        let demo, provider, rest =
            match options with
            | "--demo" :: remaining -> true, Responses.OpenAI, remaining
            | "--openrouter-free" :: remaining -> false, Responses.OpenRouterFree, remaining
            | _ -> false, Responses.OpenAI, options
        match rest with
        | [] -> Some (folder, demo, provider, None)
        | ["--qemulator"; executable; configuration] ->
            Some (folder, demo, provider, Some { Executable = executable; Configuration = configuration; Qpc = false })
        | ["--qpc"; executable; configuration] ->
            Some (folder, demo, provider, Some { Executable = executable; Configuration = configuration; Qpc = true })
        | _ -> None
    | [] -> None

[<EntryPoint>]
let main args =
    match parseArguments args with
    | Some (folder, demo, provider, emulator) ->
        let free = provider = Responses.OpenRouterFree
        let keyVariable = if free then "OPENROUTER_API_KEY" else "OPENAI_API_KEY"
        let key = Environment.GetEnvironmentVariable(keyVariable)
        let model =
            match Environment.GetEnvironmentVariable("QLCHAT_MODEL") with
            | model when not (String.IsNullOrWhiteSpace model) -> model.Trim()
            | _ -> "gpt-4.1-mini"
        if not demo && String.IsNullOrWhiteSpace key then
            let message = if free then "Run QL Chat Free to set up an OpenRouter key, or set OPENROUTER_API_KEY." else "Set OPENAI_API_KEY in this Windows session, or start with --demo."
            Console.Error.WriteLine(message)
            2
        elif free && not (Regex.IsMatch(key.Trim(), @"\Ask-or-[A-Za-z0-9_-]+\z")) then
            Console.Error.WriteLine("The OpenRouter key format is invalid. Run the Windows OpenRouter key setup again.")
            2
        else
            use shutdown = new CancellationTokenSource()
            use http = new HttpClient(new HttpClientHandler(AllowAutoRedirect = false), Timeout = Timeout.InfiniteTimeSpan)
            if not demo then
                http.DefaultRequestHeaders.Authorization <- AuthenticationHeaderValue("Bearer", key.Trim())
            Environment.SetEnvironmentVariable("OPENAI_API_KEY", null, EnvironmentVariableTarget.Process)
            Environment.SetEnvironmentVariable("OPENROUTER_API_KEY", null, EnvironmentVariableTarget.Process)
            let ask =
                fun selection ->
                    if demo then Responses.demo
                    elif free then Responses.askWithProvider provider http selection
                    else Responses.ask http selection
            Console.CancelKeyPress.Add(fun event -> event.Cancel <- true; shutdown.Cancel())
            try
                let fullPath = Path.GetFullPath(folder)
                Directory.CreateDirectory(fullPath) |> ignore
                use folderLock = File.Open(Path.Combine(fullPath, ".qlchat.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None)
                let mode = if demo then "offline demo" elif free then "OpenRouter Free" else model
                Console.WriteLine($"QL Chat bridge ({mode})")
                Console.WriteLine($"Watching {fullPath}. Press Ctrl+C to stop.")
                let suffix = if demo then "-demo-chats" elif free then "-openrouter-chats" else "-chats"
                let storage = Path.TrimEndingDirectorySeparator(fullPath) + suffix
                let run = watch fullPath storage provider model ask openInBrowser
                let session =
                    match emulator with
                    | Some settings -> runWithEmulator settings shutdown run
                    | None -> run shutdown.Token
                session.GetAwaiter().GetResult()
                0
            with
            | :? OperationCanceledException when shutdown.IsCancellationRequested -> 0
            | :? IOException as error ->
                Console.Error.WriteLine($"Shared folder unavailable or already in use. {error.Message}")
                1
            | :? UnauthorizedAccessException ->
                Console.Error.WriteLine("The shared folder must be writable.")
                1
            | :? Win32Exception as error ->
                Console.Error.WriteLine($"Could not start the emulator. {error.Message}")
                1
    | None ->
        Console.Error.WriteLine("Usage: QLChat.Bridge <shared-folder> [--demo | --openrouter-free] [--qemulator <exe> <config> | --qpc <exe> <ini>]")
        2
