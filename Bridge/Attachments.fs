module Attachments

open System
open System.IO
open System.Text
open Chats

let limit = 128 * 1024

let private supported (name: string) =
    [ ".txt"; ".log"; ".bas"; ".ssb"; ".lst"; "_txt"; "_log"; "_bas"; "_ssb"; "_lst" ]
    |> List.exists (fun extension -> name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))

let private linked (attributes: FileAttributes) = attributes.HasFlag(FileAttributes.ReparsePoint)

let private decode (bytes: byte array) =
    let utf8 = UTF8Encoding(false, true)
    try
        match bytes with
        | [||] -> ""
        | _ when bytes.AsSpan().StartsWith([| 0xEFuy; 0xBBuy; 0xBFuy |]) ->
            utf8.GetString(bytes, 3, bytes.Length - 3)
        | _ when bytes.AsSpan().StartsWith([| 0xFFuy; 0xFEuy |]) ->
            UnicodeEncoding(false, false, true).GetString(bytes, 2, bytes.Length - 2)
        | _ when bytes.AsSpan().StartsWith([| 0xFEuy; 0xFFuy |]) ->
            UnicodeEncoding(true, false, true).GetString(bytes, 2, bytes.Length - 2)
        | _ ->
            try utf8.GetString(bytes)
            with :? DecoderFallbackException ->
                CodePagesEncodingProvider.Instance.GetEncoding(1252).GetString(bytes)
    with :? DecoderFallbackException ->
        raise (ChatError "Could not decode this text file.")

type Inbox(folder: string) =
    let mutable choices : Map<int, string> = Map.empty

    let directory () =
        let entry = DirectoryInfo(folder)
        entry.Refresh()
        if not entry.Exists || linked entry.Attributes then
            raise (ChatError "The Windows attachment folder is unavailable or is a link.")
        entry

    member _.Folder = folder

    member _.List() =
        Directory.CreateDirectory(folder) |> ignore
        (directory ()).EnumerateFiles()
        |> Seq.filter (fun entry -> supported entry.Name && not (linked entry.Attributes))
        |> Seq.map (fun entry -> entry.Name)
        |> Seq.sortBy _.ToUpperInvariant()
        |> Seq.toArray

    member _.SetChoices(values) =
        choices <- Map.ofList values

    member _.Select(number) =
        let name =
            choices |> Map.tryFind number
            |> Option.defaultWith (fun () -> raise (ChatError "Open /attach and select a file from the list."))
        let path = Path.Combine((directory ()).FullName, name)
        if not (File.Exists(path)) then raise (ChatError "That file is no longer in the attachment folder.")
        if linked (File.GetAttributes(path)) then raise (ChatError "Choose a regular file in the attachment folder.")
        use stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read)
        // On Windows the open handle denies concurrent writes and replacement while reading.
        directory () |> ignore
        if linked (File.GetAttributes(path)) then raise (ChatError "Choose a regular file in the attachment folder.")
        if stream.Length > int64 limit then
            raise (ChatError "This file exceeds 128 KiB. Put a smaller excerpt in the attachment folder.")
        let bytes = Array.zeroCreate<byte> (int stream.Length)
        stream.ReadExactly(bytes)
        let content = (decode bytes).ReplaceLineEndings("\n")
        if String.IsNullOrWhiteSpace(content) ||
           (content |> Seq.exists (fun c -> Char.IsControl(c) && c <> '\n' && c <> '\t')) then
            raise (ChatError "This file is empty or contains non-text data.")
        { Name = name; Content = content }
