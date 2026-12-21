module Citations

open System
open System.Collections.Generic
open System.Text
open System.Text.RegularExpressions
open Chats

type Annotation = { Start: int; Finish: int; Title: string; Url: string }
type Part = { Text: string; Annotations: Annotation list }

let webUri (url: string) =
    match Uri.TryCreate(url, UriKind.Absolute) with
    | true, uri when url.Length <= 4096 && not (Seq.exists Char.IsControl url) &&
                     (uri.Scheme = Uri.UriSchemeHttps || uri.Scheme = Uri.UriSchemeHttp) &&
                     uri.Host <> "" && uri.UserInfo = "" -> Some uri
    | _ -> None

let private markdownLink = Regex(@"\[([^\]\r\n]*)\]\((https?://[^\s()]+)\)", RegexOptions.IgnoreCase)

let private utf16Offsets (text: string) =
    let offsets = ResizeArray<int>()
    let mutable offset = 0
    offsets.Add(offset)
    for rune in text.EnumerateRunes() do
        offset <- offset + rune.Utf16SequenceLength
        offsets.Add(offset)
    offsets.ToArray()

let format (existing: Source list) (parts: Part list) =
    let byUrl = Dictionary<string, Source>(StringComparer.Ordinal)
    for source in existing do byUrl[source.Url] <- source
    let mutable number = existing |> List.tryLast |> Option.map _.Number |> Option.defaultValue 0
    let used = Dictionary<int, Source>()

    let render part =
        let text = part.Text
        let offsets = utf16Offsets text
        let position index =
            if index >= 0 && index < offsets.Length then offsets[index] else text.Length
        let links = markdownLink.Matches(text) |> Seq.cast<Match> |> Seq.toArray
        let mutable outputPosition = 0
        let writer = StringBuilder()
        let seen = HashSet<struct (int * int)>()
        let annotations =
            part.Annotations
            |> List.choose (fun annotation ->
                webUri annotation.Url |> Option.map (fun uri -> annotation, uri))
            |> List.sortBy (fun (annotation, _) -> position annotation.Finish)

        for annotation, uri in annotations do
            let source =
                match byUrl.TryGetValue(uri.AbsoluteUri) with
                | true, known -> known
                | false, _ ->
                    number <- number + 1
                    let title =
                        if String.IsNullOrWhiteSpace(annotation.Title) then uri.IdnHost
                        else annotation.Title.ReplaceLineEndings(" ").Trim()
                    let created = { Number = number; Title = title; Url = uri.AbsoluteUri }
                    byUrl.Add(created.Url, created)
                    created
            used[source.Number] <- source
            let first, last = position annotation.Start, position annotation.Finish
            if seen.Add(struct (last, source.Number)) then
                let annotatedLink =
                    links |> Array.tryFind (fun link ->
                        link.Index >= outputPosition && link.Index >= first - 1 &&
                        link.Index + link.Length <= last + 1 &&
                        (webUri link.Groups[2].Value |> Option.exists (fun target -> target.AbsoluteUri = source.Url)))
                match annotatedLink with
                | Some link ->
                    writer.Append(text, outputPosition, link.Index - outputPosition) |> ignore
                    writer.Append($"[{source.Number}]") |> ignore
                    outputPosition <- link.Index + link.Length
                | None ->
                    let finish = max outputPosition last
                    writer.Append(text, outputPosition, finish - outputPosition) |> ignore
                    writer.Append($" [{source.Number}]") |> ignore
                    outputPosition <- finish

        writer.Append(text, outputPosition, text.Length - outputPosition).ToString()

    let answer = parts |> List.map render |> String.concat "\n\n"
    answer, (used.Values |> Seq.sortBy _.Number |> Seq.toList)
