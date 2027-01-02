# Generate only into Build-Client's scratch directory. Pin the full LMP 0.29.2
# inputs after newline normalization, including the order of event registration.
function New-NspCrewSource([string]$Source, [string]$Output) {
    $name = [IO.Path]::GetFileName($Source)
    $expected = @{
        'VesselCrewEvents.cs' = '605156345FA1509D5DA8FDDCCDF061107AC182376C6E698DAE00E647206ED53D'
        'VesselCrewSystem.cs' = '8955D6E4D6B65E46C3611F2FFCD8892D2A3A3DA7270972F43B0359E73CE69B35'
        'VesselRemoveEvents.cs' = 'E86DD6802AFE99608584B00EB83C554BDF90EFD042E36F4D62410EBD9D32A99A'
        # Either upstream or the same file after applying the observer's HoldRemoval guard.
        'VesselRemoveMessageHandler.cs' = @('98D80556C8D2FEBC87DEFFC5084B4DB5EC86F8AFB23882EFA2CF706422B5E077',
            '75F5339E055BE3942FB4F4A2C673D7908742BCD9693EC71037F595F93F4601A9')
        'KerbalSystem.cs' = '79A2CE94DB76F2F9E9CADF506AB743F27351B785A3E03B76563FE8B101661DAC'
    }
    if (!$expected.ContainsKey($name)) { throw "Unknown crew input $name" }
    $text = [IO.File]::ReadAllText($Source).Replace("`r`n","`n")
    $hash = [Security.Cryptography.SHA256]::Create()
    try { $actual = [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-','') }
    finally { $hash.Dispose() }
    if ($actual -notin $expected[$name]) { throw "Unexpected LMP crew source $name" }

    switch ($name) {
        'VesselCrewEvents.cs' {
            # Use KSP's actual seat-to-seat transfer instead of racing its
            # separate onCrewOnEva callback. Keep the Luna board postfix.
            $text = $text.Substring(0, $text.IndexOf('            LunaLog.Log(')) + @'
            LmpClient.Nsp.CrewClient.Board(kerbalId, vessel);
        }

        public void OnCrewModified(Vessel vessel)
        {
            LmpClient.Nsp.CrewClient.Modified(vessel);
        }
    }
}
'@
        }
        'VesselCrewSystem.cs' {
            foreach ($action in 'Add','Remove') {
                $method = if ($action -eq 'Add') { 'Enable' } else { 'Disable' }
                $text = $text.Replace("GameEvents.onCrewOnEva.$action(VesselCrewEvents.OnCrewEva);",
                    "LmpClient.Nsp.CrewClient.$method();")
                $text = $text.Replace("            EvaEvent.onCrewEvaReady.$action(VesselCrewEvents.CrewEvaReady);`n",'')
            }
        }
        'VesselRemoveMessageHandler.cs' {
            $anchor = '!VesselCommon.IsSpectating && FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == msgData.VesselId'
            if (!$text.Contains($anchor)) { throw 'Expected Luna active vessel guard' }
            $text = $text.Replace($anchor,'LmpClient.Nsp.CrewClient.ProtectActive(msgData.VesselId, msgData.AddToKillList, msgData.Reason)')
        }
        'VesselRemoveEvents.cs' {
            $anchor = '            //Only send the vessel remove msg if we own the unloaded update lock'
            $text = $text.Replace($anchor, "            if (LmpClient.Nsp.CrewClient.IsBoarding(dyingVessel)) return;`n$anchor")
        }
        'KerbalSystem.cs' {
            $anchor = '            existingProtoCrew.courage = newProtoCrew.courage;'
            $text = $text.Replace($anchor, "            existingProtoCrew.InventoryNode = newProtoCrew.InventoryNode?.CreateCopy();`n$anchor")
        }
    }

    $generated = Join-Path $Output "Crew-$name"
    if (Test-Path -LiteralPath $generated) { throw "Duplicate crew output $name" }
    [IO.File]::WriteAllText($generated, $text, [Text.UTF8Encoding]::new($false))
    return $generated
}
