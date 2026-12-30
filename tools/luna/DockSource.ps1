function New-NspDockSource([string]$Source, [string]$OutDir) {
    $name = Split-Path -Leaf $Source
    $text = [IO.File]::ReadAllText($Source)
    if ($name -eq 'VesselUndock.cs') {
        $old = 'protoPart.partRef.Undock(DockedInfo);'
        $end = 'VesselUndockSystem.Singleton.IgnoreEvents = false;'
        $last = 'VesselUndockSystem.Singleton.ManuallyUndockingVesselId = Guid.Empty;'
        foreach ($line in $old, $end, $last) {
            if ([regex]::Matches($text, [regex]::Escape($line)).Count -ne 1) { throw "Unexpected remote split in $name" }
        }
        $call = 'if (!LmpClient.Systems.VesselProtoSys.NspDocking.RemoteSplit(protoPart.partRef, vessel, NewVesselId, DockedInfo)) return;'
        $text = $text.Replace($old, "try { $call").Replace($end, "} finally { $end").Replace($last, "$last }")
        $result = Join-Path $OutDir $name
        [IO.File]::WriteAllText($result, $text)
        return $result
    }
    $hooks = if ($name -eq 'VesselProtoEvents.cs') {
        @{
            'System.MessageSender.SendVesselMessage(partFrom.vessel, reason: "Parts coupled");' = 'if (NspDocking.Defer(partFrom, partTo)) return;'
            'System.MessageSender.SendVesselMessage(part.vessel, reason: "Part undocked (new vessel)");' = 'NspDocking.AfterSplit(part, originalVessel);'
            'System.MessageSender.SendVesselMessage(part.vessel, reason: "Part decoupled (new vessel)");' = 'NspDocking.AfterSplit(part, originalVessel);'
        }
    } elseif ($name -eq 'VesselProtoSystem.cs') {
        @{ 'var liveCount = vessel.parts.Count;' = 'if (NspDocking.Pending(vessel)) return false;' }
    } else { throw 'Unknown Luna source file' }
    foreach ($line in $hooks.Keys) {
        if ([regex]::Matches($text, [regex]::Escape($line)).Count -ne 1) { throw "Unexpected docking hook in $name" }
        $text = $text.Replace($line, $hooks[$line] + "`n            " + $line)
    }
    $result = Join-Path $OutDir $name
    [IO.File]::WriteAllText($result, $text)
    $result
}
