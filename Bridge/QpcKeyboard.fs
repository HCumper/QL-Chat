module QpcKeyboard

open System
open System.IO
open System.Security.Cryptography

let tryPrepareImage emulatorDirectory profileDirectory =
    let original = Path.Combine(emulatorDirectory, "smsqe.bin")
    if not (File.Exists original) then None
    else
        let image = File.ReadAllBytes original
        // Offsets and branch displacements apply to the stock QPC SMSQ/E 3.38 image.
        let stockHash = "959E8ED3BFE04B0D67533A7663F045344003DCF7D8D7A532DB0ADCBB5BE2A1C3"
        if Convert.ToHexString(SHA256.HashData(image)) <> stockHash then None
        else
            // smsq/qpc/kbd_poll.asm, kbp_case. The Windows driver has already
            // translated Ctrl+C to character 3. Check SYS_SWTC first so a
            // release before this poll cannot discard the switch. Freeze and
            // Break still check the modifier, and kbp_swt still checks the lock.
            let instructions =
                [ "B26E0092 6790"     // CMP.W SYS_SWTC(A6),D1 / BEQ.S kbp_swt
                  "082B00010021 6710" // BTST #kb..ctrl,kb_stat(A3) / BEQ.S kbp_send
                  "0C0100F9 6700FF58" // CMP.B #k.freez,D1 / BEQ.W kbp_freezz
                  "0C0100FF 6700FF5E" // CMP.B #k.break,D1 / BEQ.W kbp_dobreak
                ]
                |> String.concat ""
            let replacement = Convert.FromHexString(instructions.Replace(" ", ""))
            Array.blit replacement 0 image 0x1B3CE replacement.Length

            let patched = Path.Combine(profileDirectory, "qlchat-smsqe.bin")
            if not (File.Exists patched) || File.ReadAllBytes(patched) <> image then
                let temporary = Path.Combine(profileDirectory, Path.GetRandomFileName())
                try
                    File.WriteAllBytes(temporary, image)
                    File.Move(temporary, patched, true)
                finally
                    File.Delete temporary
            Some patched
