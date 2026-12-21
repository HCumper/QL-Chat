module Models

open System
open System.IO
open System.Text.Json
open System.Text.RegularExpressions
open Chats

type Selection = { Model: string; Effort: string }

let private reasoning = [ "low"; "medium"; "high"; "xhigh"; "max" ]
let private presets = [
    "gpt-4.1-mini", []
    "gpt-6-luna", "none" :: reasoning
    "gpt-6.1-terra", "none" :: reasoning
    "gpt-6.2-sol", reasoning
    "gpt-6.3-astra", reasoning
]

let private modelId = Regex(@"\A[A-Za-z0-9][A-Za-z0-9._:-]{0,199}\z")
let private explicitEfforts = "none" :: "minimal" :: reasoning
let private defaults = { Model = ""; Effort = "auto" }
let private belongsTo family (model: string) =
    model = family || model.StartsWith(family + "-", StringComparison.Ordinal)

let private choices model =
    if belongsTo "gpt-4.1" model || belongsTo "gpt-4o" model then Some []
    else
        let baseId = Regex.Replace(model, @"-\d{4}-\d{2}-\d{2}\z", "")
        presets |> List.tryPick (fun (id, efforts) -> if baseId = id then Some efforts else None)

let private supports model effort =
    effort = "auto" ||
    (List.contains effort explicitEfforts && (choices model |> Option.forall (List.contains effort)))

let effective defaultModel selection =
    let model = if selection.Model = "" then defaultModel else selection.Model
    { Model = model; Effort = if supports model selection.Effort then selection.Effort else "auto" }

let private reasons selection =
    selection.Effort <> "none" &&
    (selection.Effort <> "auto" ||
     Regex.IsMatch(selection.Model, @"\A(?:gpt-[56](?:[-.]|$)|o[1-9](?:-|$))"))

let outputBudget selection =
    if not (reasons selection) then 1000
    else
        match selection.Effort with
        | "minimal" | "low" -> 4096
        | "high" -> 16384
        | "xhigh" | "max" -> 25000
        | _ -> 8192

let timeLimit selection =
    TimeSpan.FromSeconds(if reasons selection then 240 else 65)

let read (path: string) =
    if not (File.Exists(path)) then defaults
    else
        try
            let value = JsonSerializer.Deserialize<Selection>(File.ReadAllText(path))
            if isNull (box value) || isNull value.Model ||
               (value.Model <> "" && not (modelId.IsMatch(value.Model))) ||
               (value.Effort <> "auto" && not (List.contains value.Effort explicitEfforts)) then
                raise (JsonException "Invalid model preferences.")
            value
        with :? JsonException ->
            Console.Error.WriteLine("Could not read QL Chat model preferences. Using defaults.")
            defaults

let save path selection =
    Directory.CreateDirectory(Path.GetDirectoryName(path: string)) |> ignore
    writeTextAtomically path (JsonSerializer.Serialize(selection, JsonSerializerOptions(WriteIndented = true)))

let private selected selection =
    [ $"Model  {selection.Model}"; $"Effort  {selection.Effort}" ] |> List.collect (wrap >> Seq.toList)

let command defaultModel current operation argument =
    let active = effective defaultModel current
    match operation, argument with
    | "model", "" ->
        let menu = presets |> List.mapi (fun i (id, _) -> $"{i + 1}  {id}")
        None, selected active @ [ ""; "Use /model NUMBER or /model MODEL-ID."; "Use /model default to restore the Windows default."; "Model access depends on your API project."; "" ] @ menu
    | "model", requested ->
        let model =
            if requested.Equals("default", StringComparison.OrdinalIgnoreCase) then ""
            else
                match Int32.TryParse requested with
                | true, index when index >= 1 && index <= presets.Length -> fst presets[index - 1]
                | true, _ -> raise (ChatError "Choose a number shown by /model.")
                | _ when modelId.IsMatch(requested) -> requested
                | _ -> raise (ChatError "Enter an OpenAI model ID or a number shown by /model.")
        let candidate = { current with Model = model }
        let next = effective defaultModel candidate
        let notice =
            if candidate.Effort <> next.Effort then [ "Effort returned to auto for this model." ]
            else []
        Some { candidate with Effort = next.Effort }, selected next @ notice
    | "effort", "" ->
        let allowed =
            match choices active.Model with
            | Some [] -> "This model uses auto only."
            | Some efforts -> "Available: " + String.concat ", " ("auto" :: efforts)
            | None -> "Options depend on the model: " + String.concat ", " ("auto" :: explicitEfforts)
        None, selected active @ (wrap allowed |> Seq.toList) @ [ "Use /effort LEVEL. Auto uses the model's default." ]
    | "effort", requested ->
        let effort = requested.ToLowerInvariant()
        if not (supports active.Model effort) then
            raise (ChatError "That effort is unavailable for this model. See /effort.")
        let next = { current with Effort = effort }
        Some next, selected (effective defaultModel next)
    | _ -> raise (ChatError "Unknown model command.")
