function New-NspClockSource([string]$Source,[string]$OutDir) {
    $name=Split-Path -Leaf $Source
    $text=[IO.File]::ReadAllText($Source).Replace("`r`n","`n")
    $c='LmpClient.Nsp.ClockClient'
    $hooks=switch ($name) {
        'ModApiMessageHandler.cs' {
            $mark='if (!(msg.Data is ModMsgData msgData)) return;'
            @{ $mark = "$mark`n            if ($c.Receive(msgData)) return;" }
        }
        'WarpSystem.cs' {
            $mark='public bool WarpValidation()'+"`n        {"
            $start='base.OnEnabled();'
            $end='base.OnDisabled();'
            $set='if (_currentSubspace != value)'
            $get='return Subspaces.ContainsKey(subspace) ? TimeSyncSystem.ServerClockSec + Subspaces[subspace] : 0d;'
            @{
                $mark = "$mark`n            if ($c.Active) return true;"
                $start = "$start`n            $c.Start();`n            SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, $c.Tick));"
                $end = "$c.End();`n            $end"
                $set = "if ($c.Active) value = 0;`n                $set"
                $get = "if ($c.HasClock) return $c.Target;`n            $get"
            }
        }
        'WarpEvents.cs' {
            $mark='public void OnTimeWarpChanged()'+"`n        {"
            @{ $mark = "$mark`n            if ($c.Active) { $c.OnRate(); return; }" }
        }
        'TimeSyncSystem.cs' {
            $mark='private static bool CurrentlyWarping => WarpSystem.Singleton.CurrentSubspace == -1;'
            @{ $mark = "private static bool CurrentlyWarping => $c.Warping || WarpSystem.Singleton.CurrentSubspace == -1;" }
        }
        default { throw 'Unexpected time source' }
    }
    foreach($entry in $hooks.GetEnumerator()) {
        if([regex]::Matches($text,[regex]::Escape($entry.Key)).Count -ne 1){throw "Unexpected clock hook in $name $($entry.Key)"}
        $text=$text.Replace($entry.Key,$entry.Value)
    }
    $result=Join-Path $OutDir $name
    [IO.File]::WriteAllText($result,$text)
    $result
}
