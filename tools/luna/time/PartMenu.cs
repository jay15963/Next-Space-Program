using System;
using System.Linq;
using HarmonyLib;
using LmpClient.VesselUtilities;
using LmpCommon.Message.Data;
using Order = global::Nsp.Time.PartOrder;

namespace LmpClient.Nsp
{
    [HarmonyPatch(typeof(UIPartActionFieldItem), "SetFieldValue")]
    internal static class PartMenu
    {
        private static long seq, last, lastResult;
        private static bool applying;
        private static Vessel Active => HighLogic.LoadedSceneIsFlight && FlightGlobals.ready ?
            FlightGlobals.ActiveVessel : null;
        internal static bool Copilot => VesselCommon.IsSpectating && Active != null && FlightKeys.Joined == Active.id;
        internal static bool Sharing => ClockClient.HasClock && !ClockClient.Paused && FlightKeys.Crew > 1 &&
            Active != null && !Active.packed && (Copilot || FlightChannel.Own(Active.id));

        internal static void Clear() { last = lastResult = seq = 0; applying = false; }

        private static Order NewOrder(Part p, PartModule m, string name, byte kind)
        {
            var clock = ClockClient.Current;
            int index = m == null ? -1 : p.Modules.IndexOf(m);
            if (m != null && index < 0 || p.flightID == 0 || string.IsNullOrEmpty(name)) return null;
            return new Order {
                Session=clock.Session, Seq=++seq, Focus=FlightKeys.Focus, Revision=clock.Revision,
                Stamp=clock.Ticks, Vessel=p.vessel.id, Part=p.flightID, Slot=index,
                Module=m == null ? "" : m.moduleName, Name=name, Kind=kind
            };
        }

        internal static bool AllowButton(UIPartActionButton row)
        {
            if (applying || row == null || row.Part == null || row.Part.vessel != Active || Active == null) return true;
            if (!Sharing) return !VesselCommon.IsSpectating && !ClockClient.Paused;
            if (row.Evt == null) return false;
            var order = NewOrder(row.Part,row.IsModule ? row.PartModule : null,row.Evt.name,Order.Button);
            if (order != null) FlightChannel.Send(Order.Channel,order.Encode());
            return false;
        }

        [HarmonyPrefix]
        private static bool Change(UIPartActionFieldItem __instance, object __0)
        {
            var row = __instance;
            if (applying || row == null || row.Part == null || row.Part.vessel != Active || Active == null) return true;
            if (!Sharing) return !VesselCommon.IsSpectating && !ClockClient.Paused;
            var field = row.Field;
            if (field == null) return false;
            var order = NewOrder(row.Part,row.PartModule,field.name,Order.Number);
            if (order == null) return false;
            if (__0 is bool flag) { order.Kind=Order.Toggle; order.Value=flag ? 1 : 0; }
            else if (__0 is string option && field.uiControlFlight is UI_ChooseOption)
            { order.Kind=Order.Option; order.Text=option; }
            else if (__0 is float || __0 is double || __0 is int) order.Value=Convert.ToDouble(__0);
            else return !Copilot;
            FlightChannel.Send(Order.Channel,order.Encode());
            return false;
        }

        private static void Refresh(Part part)
        {
            var window = UIPartActionController.Instance?.ItemListGet(part);
            if (window != null) window.displayDirty = true;
        }

        internal static void RefreshButtons(Vessel v, uint partId)
        {
            if (v != null && v.loaded)
            {
                var p = v.parts.FirstOrDefault(a => a != null && a.flightID == partId);
                if (p != null) Refresh(p);
            }
        }

        private static bool FieldValue(BaseField f, Order order, object old, out object value)
        {
            value = null;
            var ui = f.uiControlFlight;
            double x=order.Value;
            if (order.Kind == Order.Toggle && old is bool && ui is UI_Toggle) value = x != 0;
            if (order.Kind == Order.Option && old is string && ui is UI_ChooseOption options &&
                options.options != null && options.options.Contains(order.Text)) value = order.Text;
            if (order.Kind == Order.Number)
            {
                bool allowed = ui is UI_FloatRange range && x >= range.minValue && x <= range.maxValue ||
                    ui is UI_FloatEdit edit && x >= edit.minValue && x <= edit.maxValue ||
                    ui is UI_ChooseOption choices && choices.options != null && x >= 0 &&
                    x < choices.options.Length && x == Math.Truncate(x);
                if (!allowed) return false;
                if (old is float) value = (float)x;
                else if (old is double) value = x;
                else if (old is int && x == Math.Truncate(x) && x >= int.MinValue && x <= int.MaxValue)
                    value = (int)x;
            }
            return value != null;
        }

        private static bool Apply(Order c, Part p, PartModule m)
        {
            if (c.Kind == Order.Button)
            {
                if (c.Result) { Refresh(p); return true; }
                var evt = (m == null ? p.Events : m.Events)[c.Name];
                if (evt == null || !evt.active || !evt.guiActive || evt.EventIsDisabledByVariant ||
                    !InputLockManager.IsUnlocked(ControlTypes.ACTIONS_SHIP) ||
                    evt.requireFullControl && !InputLockManager.IsUnlocked(ControlTypes.TWEAKABLES_FULLONLY)) return false;
                // Engines already have explicit state replication. Luna's second
                // method call would start thrust and fuel use on every spectator.
                if (m != null && !(m is ModuleEngines) &&
                    ModuleStore.FieldModuleStore.CustomizedModuleBehaviours.TryGetValue(
                    m.moduleName,out var custom) && custom.CustomizedMethods.ContainsKey(evt.name))
                    Events.PartModuleEvent.onPartModuleMethodCalling.Fire(m,evt.name);
                evt.Invoke();
                if (m is ModuleEngines) EngineHandoff.Changed();
                if (p != null) Refresh(p);
                return true;
            }
            var f = (m == null ? p.Fields : m.Fields)[c.Name];
            if (f == null || !f.guiActive || !f.guiInteractable || f.uiControlFlight == null) return false;
            if (!c.Result && !InputLockManager.IsUnlocked(f.uiControlFlight.requireFullControl ?
                    ControlTypes.TWEAKABLES_FULLONLY : ControlTypes.TWEAKABLES_ANYCONTROL)) return false;
            var old = f.GetValue(f.host);
            if (!FieldValue(f,c,old,out var value)) return false;
            if (!Equals(old,value))
            {
                if (!f.SetValue(value,f.host)) return false;
                if (!c.Result) f.uiControlFlight.onFieldChanged?.Invoke(f,old);
                var actual = f.GetValue(f.host);
                if (actual is string text) c.Text = text;
                else if (actual is bool state) c.Value = state ? 1 : 0;
                else if (actual is float || actual is double || actual is int) c.Value = Convert.ToDouble(actual);
            }
            return true;
        }

        internal static void Receive(ModMsgData msg)
        {
            if (msg.Relay || !msg.Reliable || !Sharing) return;
            var clock = ClockClient.Current;
            var c = Order.Parse(msg.Data,msg.NumBytes);
            if (c == null || c.Session != clock.Session || c.Focus != FlightKeys.Focus ||
                c.Vessel != Active.id || c.Ticket <= (c.Result ? lastResult : last) ||
                c.Result != Copilot || clock.Ticks - c.Stamp > TimeSpan.TicksPerSecond) return;
            if (c.Result) lastResult = c.Ticket;
            else last = c.Ticket;
            if (!c.Result && (!Active.IsControllable || !FlightChannel.Own(Active.id))) return;
            var p = Active.parts.FirstOrDefault(x => x != null && x.flightID == c.Part);
            if (p == null || p.vessel != Active || c.Slot >= p.Modules.Count) return;
            var m = c.Slot == -1 ? null : p.Modules[c.Slot];
            if (c.Slot >= 0 && (m == null || m.moduleName != c.Module)) return;
            try
            {
                applying = true;
                bool accepted = Apply(c,p,m);
                LunaLog.Log($"NSP menu ticket={c.Ticket} key={c.Name} accepted={accepted} replica={c.Result}");
                if (!c.Result && accepted)
                {
                    c.Result = true;
                    FlightChannel.Send(Order.Channel,c.Encode());
                }
            }
            catch (Exception e)
            {
                LunaLog.LogWarning("NSP menu action refused: " + e.GetType().Name);
            }
            finally { applying = false; }
        }
    }
}
