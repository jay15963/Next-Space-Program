function New-NspObserverSource([string]$Source, [string]$OutDir) {
    $name = Split-Path -Leaf $Source
    $text = [IO.File]::ReadAllText($Source)
    $receiver = 'LmpClient.Systems.VesselProtoSys.NspReceiver'
    $hooks = switch ($name) {
        'VesselProtoSystem.cs' {
            @{
                'base.OnDisabled();' = 'NspReceiver.Reset();'
                'var forceReload = vesselProto.ForceReload;' = 'var sourceTime = vesselProto.GameTime;'
                'VesselsUnableToLoad.Remove(vesselId);' = 'if (NspReceiver.Accept(protoVessel, sourceTime, forceReload)) continue;'
            }
        }
        'VesselRemoveMessageHandler.cs' {
            @{ 'if (!(msg.Data is VesselRemoveMsgData msgData)) return;' = "if ($receiver.HoldRemoval(msgData.VesselId, msgData.Reason)) return;" }
        }
        'VesselCoupleMessageHandler.cs' {
            @{ 'if (!(msg.Data is VesselCoupleMsgData msgData)) return;' = "if ($receiver.HoldCouple(msgData.PartFlightId, msgData.CoupledPartFlightId)) return;" }
        }
        { $_ -in 'VesselUndock.cs', 'VesselDecouple.cs' } {
            @{ 'var vessel = FlightGlobals.FindVessel(VesselId);' = "if ($receiver.StaleSplit(PartFlightId, GameTime, NewVesselId)) return;" }
        }
        default { throw 'Unexpected observer source' }
    }
    foreach ($line in $hooks.Keys) {
        if ([regex]::Matches($text, [regex]::Escape($line)).Count -ne 1) { throw "Unexpected observer hook in $name" }
        $text = $text.Replace($line, $line + "`n                " + $hooks[$line])
    }
    $result = Join-Path $OutDir $name
    [IO.File]::WriteAllText($result, $text)
    $result
}
