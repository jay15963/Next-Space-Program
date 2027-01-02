using System;
using System.Globalization;
using LmpCommon.Enums;
using LmpCommon.Message.Data;
using UnityEngine;
using W = global::Nsp.Career.CareerWire;

namespace LmpClient.Nsp
{
    internal static class CareerClient
    {
        private const string Hover = "NSP.Agency";
        private static readonly CultureInfo Br = CultureInfo.GetCultureInfo("pt-BR");
        private static long session;
        private static W balance, preview, pending;
        private static string target="", funds="", science="", notice="";
        private static bool open, locked;
        private static float retryAt;
        private static int drawn;
        private static long Current => MainSystem.NetworkState==ClientState.Running && ClockClient.HasClock ? ClockClient.Current.Session : 0;
        private static bool Visible => balance!=null && session==Current && !ClockClient.Paused &&
            HighLogic.LoadedScene==GameScenes.SPACECENTER && !(PauseMenu.exists && PauseMenu.isOpen);

        private static void Pointer(bool over)
        {
            if (locked==over) return;
            locked=over;
            if (over) InputLockManager.SetControlLock(ControlTypes.KSC_FACILITIES,Hover);
            else InputLockManager.RemoveControlLock(Hover);
        }

        internal static void Tick()
        {
            if (session!=Current)
            {
                session=Current; balance=preview=pending=null;
                target=funds=science=notice=""; open=false;
            }
            if (!Visible || UnityEngine.Time.frameCount-drawn>1) Pointer(false);
        }

        internal static bool Receive(ModMsgData data)
        {
            if (data.ModName!=W.Channel) return false;
            Tick();
            if (!data.Reliable || data.Relay || session==0) return true;
            var m=W.Read(data.Data,data.NumBytes);
            if (m==null || m.Session!=session || m.Op==W.Transfer) return true;
            if (m.Op!=W.Balance && (pending==null || m.Id!=pending.Id)) return true;
            if (balance!=null && (m.Generation!=balance.Generation || m.Agency!=balance.Agency ||
                m.Revision<balance.Revision || (m.Revision==balance.Revision &&
                (m.Funds!=balance.Funds || m.Science!=balance.Science)))) return true;
            if (preview!=null && preview.Revision!=m.Revision)
            { preview=null; notice="Saldo atualizado. Revise o envio."; }
            balance=m;
            if (m.Op==W.Balance) return true;
            if (m.Op==W.Busy) { retryAt=0; return true; }
            pending=null;
            if (m.Op==W.Refused) notice="Envio recusado. Confira o destino e o saldo.";
            else { notice="Transferência confirmada."; funds=science=""; }
            return true;
        }

        private static bool Amount(string text, decimal limit, out decimal amount) =>
            decimal.TryParse(text=="" ? "0" : text,NumberStyles.AllowDecimalPoint,Br,out amount) &&
            !text.EndsWith(",") && !text.StartsWith(",") && amount>=0 && amount<=limit && decimal.Round(amount,6)==amount;

        private static void Review()
        {
            target=target.Trim();
            if (target.Length==0 || string.Equals(target,balance.Agency,StringComparison.OrdinalIgnoreCase) ||
                target.IndexOfAny(new[]{'<','>','\n','\r','\0'})>=0)
            { notice="Informe o ID de outra agência."; return; }
            if (!Amount(funds,balance.Funds,out var f) || !Amount(science,balance.Science,out var s) || f+s==0)
            { notice="Confira o saldo e use vírgula, até 6 casas."; return; }
            preview=new W { Op=W.Transfer, Id=Guid.NewGuid(), Session=session, Generation=balance.Generation,
                Revision=balance.Revision, Agency=target, Funds=f, Science=s };
        }

        private static void Send()
        {
            pending=pending??preview; preview=null; // retry the original ID, revision and amounts
            notice="Aguardando o servidor…";
            retryAt=UnityEngine.Time.realtimeSinceStartup+8;
            FlightChannel.Send(W.Channel,pending.Encode());
        }

        private static string Value(decimal value) => value.ToString("0.######",Br);
        private static void Label(int y, string text) => GUI.Label(new Rect(14,y,360,24),text);
        private static string Field(string label, string value, int y, int max)
        {
            GUI.Label(new Rect(14,y,120,25),label);
            return GUI.TextField(new Rect(135,y,237,24),value,max);
        }

        internal static void Draw()
        {
            if (!Visible) return;
            drawn=UnityEngine.Time.frameCount;
            var tab=new Rect(Screen.width-256,98,182,30);
            var box=new Rect(tab.xMax-386,131,386,246);
            Pointer(tab.Contains(Event.current.mousePosition) || (open && box.Contains(Event.current.mousePosition)));
            if (GUI.Button(tab,open ? "Fechar agência" : "Agência • Laboratório"))
            { open=!open; preview=null; GUI.FocusControl(null); }
            if (!open) return;
            GUI.Box(box,"Laboratório • "+balance.Agency);
            GUI.BeginGroup(box);
            try
            {
                Label(27,"Fundos    "+Value(balance.Funds));
                Label(49,"Ciência   "+Value(balance.Science));
                var order=pending??preview;
                if (order==null)
                {
                    target=Field("Agência destino",target,77,32);
                    funds=Field("Fundos",funds,107,23);
                    science=Field("Ciência",science,137,23);
                    Label(166,notice);
                    if (GUI.Button(new Rect(14,201,358,31),"Revisar transferência")) Review();
                    return;
                }
                GUI.Label(new Rect(14,77,360,82),"Para "+order.Agency+"\nFundos    "+Value(order.Funds)+"\nCiência   "+Value(order.Science));
                if (pending==null)
                {
                    if (GUI.Button(new Rect(14,165,170,30),"Voltar")) preview=null;
                    else if (GUI.Button(new Rect(196,165,176,30),"Confirmar envio")) Send();
                }
                else if (UnityEngine.Time.realtimeSinceStartup<retryAt) Label(165,notice);
                else if (GUI.Button(new Rect(14,201,358,31), (retryAt==0 ? "Servidor ocupado" : "Sem confirmação")+" • Repetir pedido")) Send();
            }
            finally { GUI.EndGroup(); }
        }
    }
}
