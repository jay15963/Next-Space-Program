# Only affects the generated client from the pinned LMP release.
function New-NspRadminSource([string]$Source,[string]$OutDir) {
    $name=Split-Path -Leaf $Source
    $text=[IO.File]::ReadAllText($Source).Replace("`r`n","`n")
    function Set-NspRange([string]$from,[string]$until,[string]$replacement) {
        $a=$text.IndexOf($from,[StringComparison]::Ordinal)
        $b=$text.IndexOf($until,[StringComparison]::Ordinal)
        if ($a -lt 0 -or $b -le $a -or $text.LastIndexOf($from,[StringComparison]::Ordinal) -ne $a -or
            $text.LastIndexOf($until,[StringComparison]::Ordinal) -ne $b) { throw "Unexpected $name range $from .. $until" }
        $text.Substring(0,$a)+$replacement+"`n"+$text.Substring($b)
    }
    $hooks=switch ($name) {
        'MainSystem.cs' {
            # Also runs between sessions, when WarpSystem has been disposed.
            @{
                'SystemsHandler.Update();' = 'if (LmpClient.Nsp.FmrsClient.Isolated && !ForceQuit && NetworkState == ClientState.Running) { LmpClient.Nsp.FmrsClient.Tick(); return; } SystemsHandler.Update();'
                'SystemsHandler.FixedUpdate();' = 'if (!LmpClient.Nsp.FmrsClient.Isolated) SystemsHandler.FixedUpdate();'
                'SystemsHandler.LateUpdate();' = 'if (!LmpClient.Nsp.FmrsClient.Isolated) SystemsHandler.LateUpdate();'
                'WindowsHandler.Update();' = "WindowsHandler.Update();`n                LmpClient.Nsp.CareerClient.Tick();`n                LmpClient.Nsp.FmrsClient.Tick();`n                LmpClient.Nsp.QuickClient.Tick();`n                LmpClient.Nsp.WorkshopClient.Tick();`n                LmpClient.Nsp.ManeuverClient.Tick();"
                'WindowsHandler.OnGui();' = "WindowsHandler.OnGui();`n            LmpClient.Nsp.WorkshopClient.Draw();`n            LmpClient.Nsp.CareerClient.Draw();"
            }
        }
        'LunaNetworkTime.cs' {
            @{ 'LunaComputerTime.UtcNow + TimeDifference.Negate() + TimeSpan.FromMilliseconds(SimulatedMsTimeOffset)' =
               'LmpClient.Nsp.LanClock.Connection.UtcNow' }
        }
        'NetworkMain.cs' {
            $text=Set-NspRange '            if (!Socket.OSSupportsIPv6)' '            ClientConnection = new NetClient(Config.Clone());' @'
            Config.LocalAddress = LmpClient.Nsp.LanTarget.Initialize(KSPUtil.ApplicationRootPath);
'@
            @{
                'LocalAddress = IPAddress.IPv6Any,' = 'LocalAddress = IPAddress.Loopback,'
                'DualStack = true' = 'DualStack = false'
                'Config.EnableMessageType(NetIncomingMessageType.NatIntroductionSuccess);' = ''
                'Config.EnableMessageType(NetIncomingMessageType.UnconnectedData);' = ''
            }
        }
        'NetworkConnection.cs' {
            $text=Set-NspRange '            var endpoints = LunaNetUtils.CreateAddressFromString(hostname)' '            ConnectToServer(endpoints, password);' @'
            var ip = LmpClient.Nsp.LanTarget.Parse(hostname);
            var endpoints = ip != null && port == 8800 ? new[] { new IPEndPoint(ip, port) } : null;
'@
            $start='            if (MainSystem.NetworkState > ClientState.Disconnected || endpoints == null || endpoints.Length == 0)'+"`n                return;"
            @{ $start = @'
            if (MainSystem.NetworkState > ClientState.Disconnected) return;
            if (!LmpClient.Nsp.FmrsClient.ConnectionReady())
            {
                MainSystem.Singleton.Status = "NSP bloqueou a conexão. Verifique a versão do FMRS e a recuperação anterior.";
                LunaLog.LogError(MainSystem.Singleton.Status);
                return;
            }
            if (!LmpClient.Systems.SettingsSys.SettingsSystem.CurrentSettings.DisclaimerAccepted ||
                !LmpClient.Nsp.LanTarget.Allowed(NetworkMain.Config.LocalAddress, endpoints))
            {
                MainSystem.Singleton.Status = "NSP bloqueou a conexão. Confira o aviso, o IP do host e a VPN. Reinicie o KSP com o Radmin ativo.";
                LunaLog.LogError(MainSystem.Singleton.Status);
                return;
            }
            LmpClient.Nsp.LanClock.Connection.Reset();
'@ }
        }
        'NetworkReceiver.cs' {
            @{
                'NetworkServerList.HandleNatIntroductionSuccess(msg);' = ''
                'NetworkServerList.HandleServersList(msg);' = ''
                'var deserializedMsg = NetworkMain.SrvMsgFactory.Deserialize(msg, LunaNetworkTime.UtcNow.Ticks);' = @'
var peer = msg.SenderConnection;
                                    if (peer == null || !ReferenceEquals(peer, NetworkMain.ClientConnection.ServerConnection)) break;
                                    var arrival = LmpClient.Nsp.LanClock.Elapsed;
                                    var deserializedMsg = NetworkMain.SrvMsgFactory.Deserialize(msg, LunaNetworkTime.UtcNow.Ticks);
'@
                'QueueMessageToSystem(deserializedMsg as IServerMessageBase);' = @'
if (deserializedMsg is IServerMessageBase incoming)
                                        {
                                            var reply = incoming.Data as LmpCommon.Message.Data.Handshake.HandshakeReplyMsgData;
                                            if (reply == null || reply.Response == HandshakeReply.HandshookSuccessfully)
                                            {
                                                if (LmpClient.Nsp.LanClock.Connection.Observe(reply != null, incoming.Data.SentTime,
                                                    arrival, peer.AverageRoundtripTime) && reply != null)
                                                {
                                                    incoming.Data.ReceiveTime = LunaNetworkTime.UtcNow.Ticks;
                                                    LunaLog.Log("[NSP] Relógio do host sincronizado na conexão Radmin.");
                                                }
                                            }
                                            if (LmpClient.Nsp.FmrsClient.Intercept(incoming)) incoming.Recycle();
                                            else QueueMessageToSystem(incoming);
                                        }
'@
            }
        }
        'NetworkSender.cs' {
            $text=Set-NspRange '                    if (NetworkMain.ClientConnection.Status == NetPeerStatus.NotRunning)' '                if (NetworkMain.ClientConnection == null || NetworkMain.ClientConnection.Status == NetPeerStatus.NotRunning' @'
                    message.Recycle();
                    return true;
                }
'@
            @{}
        }
        'NetworkServerList.cs' {
            $text=$text.Substring(0,$text.IndexOf('        private static bool receivedNATIntroductionSuccessResponse', [StringComparison]::Ordinal))+@'
        public static void RequestServers() { Servers.Clear(); }
        public static void IntroduceToServer(long serverId) { }
    }
}
'@
            @{}
        }
        'UpdateHandler.cs' {
            $text=$text.Substring(0,$text.IndexOf('        public static IEnumerator CheckForUpdates()', [StringComparison]::Ordinal))+@'
        public static IEnumerator CheckForUpdates() { yield break; }
    }
}
'@
            @{}
        }
        default { throw "Unexpected Radmin source $name" }
    }
    if ($name -eq 'NetworkSender.cs') {
        $hooks['OutgoingMessages.Enqueue(message);'] = 'if (LmpClient.Nsp.FmrsClient.Block(message.Data)) { message.Recycle(); return; } OutgoingMessages.Enqueue(message);'
        $hooks['message.Data.SentTime = LunaNetworkTime.UtcNow.Ticks;'] = 'if (LmpClient.Nsp.FmrsClient.Block(message.Data)) { message.Recycle(); return false; } message.Data.SentTime = LunaNetworkTime.UtcNow.Ticks;'
        $hooks['NetworkMain.ClientConnection.SendMessage(outgoingMessage, message.NetDeliveryMethod, message.Channel);'] = @'
NetworkMain.ClientConnection.SendMessage(outgoingMessage, message.NetDeliveryMethod,
                    LmpClient.Nsp.QuickClient.SendChannel(message.Data, message.Channel));
'@
    }
    foreach ($key in $hooks.Keys) {
        if ([regex]::Matches($text,[regex]::Escape($key)).Count -ne 1) { throw "Unexpected $name hook $key" }
        $text=$text.Replace($key,$hooks[$key])
    }
    $dest=Join-Path $OutDir $name
    [IO.File]::WriteAllText($dest,($text -replace '(?m) +$',''))
    $dest
}
