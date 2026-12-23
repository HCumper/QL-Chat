module BasicMemory

open System
open System.IO
open System.Text
open System.Text.RegularExpressions
open Chats

let private numberedLine = Regex(@"\A([0-9]{1,5}) +\S")

let private validate (text: string) =
    if String.IsNullOrWhiteSpace(text) || text.Length > Attachments.limit then
        raise (ChatError "Use a nonempty BASIC listing up to 128 KiB.")

    let lines =
        text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n')
        |> Array.filter (String.IsNullOrWhiteSpace >> not)
        |> Array.map (fun line -> line.TrimStart(' '))
    let mutable previous = 0
    for line in lines do
        if line |> Seq.exists (fun character -> character < ' ' || character > '~') then
            raise (ChatError "Use printable ASCII in the BASIC listing.")
        let matched = numberedLine.Match(line)
        if not matched.Success then
            raise (ChatError "Every statement line must start with a BASIC line number.")
        let number = Int32.Parse(matched.Groups[1].Value)
        if number <= previous || number > 32767 then
            raise (ChatError "Use unique ascending BASIC line numbers from 1 to 32767.")
        previous <- number
    String.concat "\n" lines + "\n", lines.Length

let private replyListing (answer: string) =
    let answer = answer.ReplaceLineEndings("\n")
    let lines = answer.Split('\n')
    let fences =
        lines |> Array.indexed
        |> Array.choose (fun (index, line) ->
            if line.TrimStart().StartsWith("```", StringComparison.Ordinal) then Some index else None)
    match fences with
    | [||] -> "", answer
    | [| first; last |] when lines[last].Trim() = "```" ->
        lines[first].Trim().Substring(3).Trim().ToLowerInvariant(), String.concat "\n" lines[first + 1 .. last - 1]
    | _ -> raise (ChatError "Ask for one complete numbered SuperBASIC code block.")

let proposesLoad answer =
    try
        let language, listing = replyListing answer
        if language = "ql-memory" then
            validate listing |> ignore
            true
        else false
    with ChatError _ -> false

let private fromReply (chat: Chat) =
    let successful turn = turn.Status = "OK" && not turn.Search
    let listing turn = snd (replyListing turn.Answer) |> validate
    match List.rev chat.Turns with
    | [] -> raise (ChatError "Ask for a complete numbered SuperBASIC listing first.")
    | latest :: earlier ->
        try
            if not (successful latest) then
                raise (ChatError "Ask for a complete numbered SuperBASIC listing first.")
            listing latest
        with ChatError _ ->
            match earlier |> List.tryFind (fun turn -> successful turn && proposesLoad turn.Answer) with
            | Some proposal -> listing proposal
            | None -> reraise ()

let private fileName kind token = $"qc{kind}{token}_bas"

let private comparable (listing: string) =
    let text = StringBuilder()
    let mutable quote = '\000'
    for character in listing do
        if character = quote then
            text.Append(character) |> ignore
            quote <- '\000'
        elif quote <> '\000' then
            text.Append(character) |> ignore
        elif character = '"' || character = '\'' then
            text.Append(character) |> ignore
            quote <- character
        elif character <> ' ' then
            text.Append(Char.ToUpperInvariant(character)) |> ignore
    text.ToString()

type Exchange(folder: string) =
    let mutable captureName = None
    let mutable pendingLoad = None
    let path name = Path.Combine(folder, name)
    let device (argument: string) =
        if not (Regex.IsMatch(argument, @"\A[a-zA-Z]{3}[1-8]_\z")) then
            raise (ChatError "The QL mailbox device prefix is invalid.")
        argument
    let newToken kinds =
        Seq.initInfinite (fun _ -> Guid.NewGuid().ToString("N")[..7])
        |> Seq.find (fun token -> kinds |> List.forall (fun kind -> not (File.Exists(path (fileName kind token)))))
    let checkTicket chatId token =
        if pendingLoad <> Some (chatId, token) then
            raise (ChatError "This staged load is no longer current.")
    let readListing kind token =
        File.ReadAllText(path (fileName kind token), Encoding.Latin1)
    let matching actual expected =
        try comparable (fst (validate actual)) = comparable expected
        with ChatError _ -> false

    member _.PrepareSave(devicePrefix) =
        let prefix = device devicePrefix
        let token = newToken [ "s"; "t" ]
        let name = fileName "s" token
        captureName <- Some name
        token, [ $"Saving the program to {prefix}{name}." ]

    member _.Capture() =
        let name =
            captureName |> Option.defaultWith (fun () -> raise (ChatError "Use /savebasic to prepare a new program snapshot."))
        let source = path name
        if not (File.Exists(source)) then
            raise (ChatError "The snapshot is missing. Use /savebasic to save it.")
        use stream = File.Open(source, FileMode.Open, FileAccess.Read, FileShare.Read)
        if File.GetAttributes(source).HasFlag(FileAttributes.ReparsePoint) then
            raise (ChatError "The program snapshot must be a regular file.")
        if stream.Length > int64 Attachments.limit then
            raise (ChatError "The program snapshot exceeds 128 KiB.")
        let bytes = Array.zeroCreate<byte> (int stream.Length)
        stream.ReadExactly(bytes)
        if bytes.Length = 0 || bytes[bytes.Length - 1] <> 10uy then
            raise (ChatError "The program snapshot is empty or incomplete. Try SAVE again.")
        let content, _ = validate (Encoding.Latin1.GetString(bytes))
        { Name = name; Content = content }

    member _.PrepareLoad(chat, fromAttachment, devicePrefix) =
        let prefix = device devicePrefix
        let content, count =
            if fromAttachment then
                chat.Attachment
                |> Option.map _.Content
                |> Option.defaultWith (fun () -> raise (ChatError "Attach a numbered BASIC listing first."))
                |> validate
            else fromReply chat
        let token = newToken [ "p"; "b"; "t"; "r" ]
        let name = fileName "p" token
        let backup = fileName "b" token
        let target = path name
        let temporary = target + ".tmp"
        File.WriteAllText(temporary, content, Encoding.ASCII)
        File.Move(temporary, target)
        pendingLoad <- Some (chat.Id, token)
        let preview = wrap (content.TrimEnd('\n')) |> Seq.truncate 8 |> Seq.toList
        token,
        [ yield $"{count} numbered lines staged in {prefix}{name}."
          yield $"The current listing will be saved to {prefix}{backup}."
          yield! List.truncate 7 preview
          if preview.Length > 7 then yield "Open the staged file for the complete listing." ]

    member _.CheckBackup(chat: Chat, token) =
        checkTicket chat.Id token
        match chat.BasicProgram with
        | Some previous when not (matching (readListing "b" token) previous.Content) ->
            raise (ChatError "The program in memory changed. Use /savebasic to refresh it, then ask for the edit again.")
        | _ -> ()

    member _.VerifyLoad(chatId, token) =
        checkTicket chatId token
        let readBack = readListing "r" token
        let expected = readListing "p" token
        pendingLoad <- None
        let listing =
            try Some (fst (validate readBack))
            with ChatError _ -> None
        listing
        |> Option.filter (fun content -> comparable content = comparable expected)
        |> Option.map (fun content -> { Name = fileName "r" token; Content = content })
