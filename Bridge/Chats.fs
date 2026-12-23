module Chats

open System
open System.Globalization
open System.IO
open System.Text
open System.Text.Json
open System.Text.RegularExpressions

exception ChatError of string

type Message = { role: string; content: string }
type Source = { Number: int; Title: string; Url: string }
type Turn = { Prompt: string; Answer: string; Status: string; Search: bool; Sources: Source list option }
type Attachment = { Name: string; Content: string }
type Chat =
    { Id: string
      Title: string
      Updated: DateTimeOffset
      Turns: Turn list
      Attachment: Attachment option
      BasicProgram: Attachment option }

let displayText (text: string) =
    let ascii = StringBuilder()
    for character in text.ReplaceLineEndings("\n").Normalize(NormalizationForm.FormKD).EnumerateRunes() do
        let translated =
            match character.Value with
            | code when code >= 32 && code <= 126 -> string (char code)
            | 10 -> "\n"
            | 9 -> "    "
            | 0x2018 | 0x2019 -> "'"
            | 0x201C | 0x201D -> "\""
            | 0x2013 | 0x2014 -> "-"
            | 0x2022 -> "*"
            | _ ->
                match Rune.GetUnicodeCategory character with
                | UnicodeCategory.NonSpacingMark | UnicodeCategory.Format | UnicodeCategory.Control -> ""
                | _ -> "?"
        ascii.Append(translated) |> ignore
    ascii.ToString()

let wrap text = seq {
    let width = 72
    for paragraph in (displayText text).Split('\n') do
        let mutable line = paragraph.TrimEnd()
        while line.Length > width do
            let space = line.LastIndexOf(' ', width, width + 1)
            let cut = if space > 0 then space else width
            yield line.Substring(0, cut)
            line <- line.Substring(cut).TrimStart()
        yield line
}

let turnMessages turns = [
    for turn in turns |> List.filter (fun turn -> turn.Status = "OK") |> List.rev |> List.truncate 8 |> List.rev do
        { role = "user"; content = turn.Prompt }
        { role = "assistant"; content = turn.Answer }
]

let turnText turn =
    let status = if turn.Status = "OK" then "" else $"\n[{turn.Status}]"
    $"You: {turn.Prompt}\nAssistant:\n{turn.Answer}{status}"

let lastPrompt chat =
    chat.Turns
    |> List.tryLast
    |> Option.map (fun turn -> if turn.Search then "/search " + turn.Prompt else turn.Prompt)
    |> Option.defaultValue ""

let sources chat =
    chat.Turns |> List.collect (fun turn -> defaultArg turn.Sources [])
    |> List.distinctBy _.Number
    |> List.sortBy _.Number

let writeTextAtomically path text =
    let temporary = path + ".tmp"
    File.WriteAllText(temporary, text)
    File.Move(temporary, path, true)

type Store(folder: string) =
    let json = JsonSerializerOptions(WriteIndented = true)
    let validId (id: string) = Regex.IsMatch(id, @"\A[0-9a-fA-F]{8}\z")
    let chatFile (id: string) = Path.Combine(folder, id.ToLowerInvariant() + ".json")

    let read path =
        let chat = JsonSerializer.Deserialize<Chat>(File.ReadAllText(path), json)
        if isNull (box chat) || isNull chat.Id || not (validId chat.Id) ||
           Path.GetFileNameWithoutExtension(path) <> chat.Id || isNull chat.Title || isNull (box chat.Turns) then
            raise (ChatError "A saved chat file could not be read.")
        chat

    member _.Load(id: string) =
        if not (validId id) || not (File.Exists(chatFile id)) then
            raise (ChatError "Chat not found. Type /chats to see saved chats.")
        read (chatFile id)

    member _.New(prompt: string) =
        let id = Seq.initInfinite (fun _ -> Guid.NewGuid().ToString("N").Substring(0, 8))
                 |> Seq.find (fun id ->
                     not (File.Exists(chatFile id) || File.Exists(Path.Combine(folder, "archive", id + ".json"))))
        { Id = id; Title = prompt.Substring(0, min 55 prompt.Length); Updated = DateTimeOffset.UtcNow
          Turns = []; Attachment = None; BasicProgram = None }

    member _.Save(chat: Chat) =
        Directory.CreateDirectory(folder) |> ignore
        writeTextAtomically (chatFile chat.Id) (JsonSerializer.Serialize({ chat with Updated = DateTimeOffset.UtcNow }, json))

    member _.List() =
        if not (Directory.Exists folder) then []
        else
            Directory.EnumerateFiles(folder, "*.json")
            |> Seq.filter (Path.GetFileNameWithoutExtension >> validId)
            |> Seq.choose (fun path ->
                try Some (read path)
                with
                | :? JsonException | ChatError _ -> None)
            |> Seq.sortByDescending _.Updated
            |> Seq.toList

    member _.Archive(chat: Chat) =
        let archive = Directory.CreateDirectory(Path.Combine(folder, "archive"))
        File.Move(chatFile chat.Id, Path.Combine(archive.FullName, chat.Id + ".json"))

    member _.Export(chat: Chat) =
        let exports = Directory.CreateDirectory(Path.Combine(folder, "exports"))
        let name = "chat-" + chat.Id + ".txt"
        let body = chat.Turns |> List.map turnText |> String.concat "\n\n"
        let bibliography =
            match sources chat with
            | [] -> ""
            | values ->
                values
                |> List.map (fun source -> $"[{source.Number}] {source.Title}\n{source.Url}")
                |> String.concat "\n\n"
                |> (+) "\n\nSources\n"
        writeTextAtomically (Path.Combine(exports.FullName, name)) (chat.Title + "\n\n" + body + bibliography + "\n")
        name
