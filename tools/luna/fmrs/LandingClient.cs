using System;
using System.Collections.Concurrent;
using System.Text;
using LmpClient.Extensions;
using LmpCommon.Message.Data;
using LmpCommon.Message.Interface;
using L=global::Nsp.Time.LandingWire;
using F=global::Nsp.Time.FmrsWire;

namespace LmpClient.Nsp
{
    internal static partial class FmrsClient
    {
        private static Guid checkedPrimary,checkedStage;
        private static readonly ConcurrentQueue<L> replies=new ConcurrentQueue<L>();

        internal static bool Block(IMessageData data) => Isolated &&
            !(data is ModMsgData mod && !mod.Relay && mod.Reliable &&
              (mod.ModName==L.Channel || mod.ModName==F.Channel));

        // Only take immutable control replies on the receiver thread. KSP objects
        // and the session state machine are touched exclusively by Unity.
        internal static bool Intercept(IServerMessageBase msg)
        {
            if (msg.Data is ModMsgData data && data.ModName==L.Channel)
            {
                if (data.Reliable && !data.Relay && data.NumBytes==49 && replies.Count<16)
                {
                    var reply=L.Read(data.Data,data.NumBytes);
                    if (reply!=null) replies.Enqueue(reply);
                }
                return true;
            }
            return Isolated;
        }

        private static void CheckStage()
        {
            if (FlightGlobals.ActiveVessel==null || FmrsHooks.Selected==Guid.Empty)
            {
                Release();
                return;
            }
            checkedPrimary=FlightGlobals.ActiveVessel.id;
            checkedStage=FmrsHooks.Selected;
            state=State.Checking;
            SendStage(L.Check);
        }

        private static void SendStage(byte op)
        {
            var m=new L { Op=op, Session=session, Token=token, Primary=checkedPrimary, Booster=checkedStage };
            if (op==L.Land)
            {
                var node=SoloWorld.Instance.Landed.CreateCopy();
                node.name="";
                m.Vessel=Encoding.UTF8.GetString(node.Serialize());
            }
            FlightChannel.Send(L.Channel,m.Encode());
        }

        private static void ReceiveStage()
        {
            while(replies.TryDequeue(out var m))
            {
                if (m.Session!=session || m.Token!=token || m.Primary!=checkedPrimary ||
                    m.Booster!=checkedStage || Current!=session) continue;
                if (m.Op==L.Eligible && state==State.Checking && Solo && Now<deadline)
                {
                    state=State.Granted;
                    deadline=Now+10;
                    Notice("FMRS • Confirme o mesmo estágio em até 10 segundos.");
                }
                else if (m.Op==L.Committed && state==State.Returning)
                {
                    Release();
                    SoloWorld.Instance.Clear();
                    Notice("Estágio pousado e confirmado. O convidado já pode entrar.");
                }
                else if (m.Op==L.Denied && Isolated) Hold();
                else if (m.Op==L.Denied && state==State.Checking)
                {
                    Release();
                    Notice("FMRS • O servidor não confirmou esse estágio da separação.");
                }
            }
            if (state==State.Returning && (Now>=deadline || Current!=session)) Hold();
        }
    }
}
