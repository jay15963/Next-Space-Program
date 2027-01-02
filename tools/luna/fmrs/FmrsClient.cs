using System;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Message.Data;
using F = global::Nsp.Time.FmrsWire;
using Watch = System.Diagnostics.Stopwatch;

namespace LmpClient.Nsp
{
    // The server grants exclusivity, not permission to apply an old world to
    // Luna. Only a separate, verified fork may execute FMRS's destructive jump.
    internal interface IFmrsFork
    {
        bool TryIsolate(long session, long token, Guid primary);
        bool TryReconcile(long session, long token);
    }

    internal static partial class FmrsClient
    {
        private enum State { Idle, Reserving, Starting, Checking, Granted, Flying, Returning, Held }
        private static volatile State state;
        private static long serial, session, token;
        private static double deadline;
        private static double Now => Watch.GetTimestamp() / (double)Watch.Frequency;
        private static IFmrsFork fork;

        // A network client without the supported FMRS assembly never attaches a fork.
        internal static void Attach(IFmrsFork isolatedWorld)
        {
            if (Multiplayer || state!=State.Idle || fork!=null || isolatedWorld==null)
                throw new InvalidOperationException("Cannot replace FMRS fork");
            fork=isolatedWorld;
        }

        internal static bool Multiplayer => MainSystem.NetworkState >= ClientState.Connected || Isolated;
        internal static bool Isolated => state==State.Flying || state==State.Returning || state==State.Held;
        private static long Current => MainSystem.NetworkState==ClientState.Running &&
            ClockClient.HasClock ? ClockClient.Current.Session : 0;

        private static bool Solo => Current!=0 && ClockClient.Current.Players==1 &&
            ClockClient.Current.Rate==1 && !ClockClient.Warping && ClockClient.SecondsSinceFrame<2 &&
            SettingsSystem.CurrentSettings.PlayerName=="PilotoA" && FmrsHooks.Ready && FmrsHooks.Installed;

        internal static bool CanRequest => fork!=null && Solo && !Isolated;
        internal static bool Allowed => state==State.Flying || (state==State.Granted &&
            session==Current && Solo && Now<deadline);

        private static void Notice(string text) =>
            LunaScreenMsg.PostScreenMessage("NSP • " + text, 5f, ScreenMessageStyle.UPPER_CENTER);
        private static void Send(byte op) => FlightChannel.Send(F.Channel,F.Encode(op,session,token));

        internal static bool ConnectionReady()
        {
            FmrsHooks.Initialize();
            return FmrsHooks.Ready && !Isolated && !FmrsHooks.Recovering;
        }

        internal static void Request()
        {
            if (state!=State.Idle || !CanRequest) return;
            session=Current;
            token=++serial;
            state=State.Reserving;
            deadline=Now+8;
            Send(F.Reserve);
        }

        private static void Release()
        {
            if (session!=0 && session==Current) Send(F.Release);
            state=State.Idle;
            token=session=0;
        }

        internal static bool Receive(ModMsgData data)
        {
            if (data.ModName!=F.Channel) return false;
            if (state==State.Idle || Isolated || data.Relay || !data.Reliable ||
                !F.TryRead(data.Data,data.NumBytes,out var op,out var id,out var seq) ||
                session!=Current || id!=session || seq!=token) return true;
            if (op==F.Refused || !Solo || Now>=deadline)
            {
                Release();
                Notice("Recuperação indisponível. Aguarde o host ficar sozinho em 1×.");
            }
            else if (op==F.Reserved && state==State.Reserving)
            {
                state=State.Starting;
                Send(F.Start);
            }
            else if (op==F.Active && state==State.Starting)
            {
#if NSP_RADMIN_CLIENT
                CheckStage();
#else
                state=State.Granted;
                deadline=Now+10;
#endif
            }
            return true;
        }

        internal static bool BeginIsolation()
        {
            if (state!=State.Granted) return false;
            var primary=FlightGlobals.ActiveVessel;
            if (!Allowed || !FlightGlobals.ready || primary==null || primary.id==Guid.Empty ||
                !FlightChannel.Own(primary.id)) { Release(); return false; }
#if NSP_RADMIN_CLIENT
            if (primary.id!=checkedPrimary || FmrsHooks.Selected!=checkedStage) { Release(); return false; }
#endif
            state=State.Held;
            try
            {
                if (!fork.TryIsolate(session,token,primary.id)) { Release(); return false; }
#if NSP_RADMIN_CLIENT
                SendStage(global::Nsp.Time.LandingWire.Freeze);
#endif
                state=State.Flying;
                return true;
            }
            catch (Exception) { Hold(); return false; }
        }

        private static void Hold()
        {
            state=State.Held;
            Notice("Retorno do FMRS sem confirmação. Interrompa o teste e confira a cópia do universo.");
        }

        internal static void Finish()
        {
            if (state!=State.Flying) return;
            state=State.Returning;
            try
            {
                if (Current==session && fork.TryReconcile(session,token))
                {
#if NSP_RADMIN_CLIENT
                    SendStage(global::Nsp.Time.LandingWire.Land);
                    deadline=Now+15;
#else
                    Release();
                    Notice("Recuperação concluída. Avise o convidado para entrar novamente.");
#endif
                    return;
                }
            }
            catch (Exception) { }
            Hold();
        }

        internal static void Tick()
        {
            FmrsHooks.Initialize();
#if NSP_RADMIN_CLIENT
            if (fork==null && FmrsHooks.Installed && FmrsHooks.Ready && !Multiplayer) Attach(SoloWorld.Instance);
            ReceiveStage();
#endif
            if (state==State.Flying && (session!=Current || !FmrsHooks.Ready)) Hold();
            if (!Isolated && state!=State.Idle && (session!=Current || !Solo || Now>=deadline))
                Release();
            FmrsHooks.Tick();
        }
    }
}
