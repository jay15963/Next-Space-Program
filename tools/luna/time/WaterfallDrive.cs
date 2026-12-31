using System;
using System.Reflection;

namespace LmpClient.Nsp
{
    // No assembly reference to Waterfall. Bind only its public display API
    // on the replica. Never call a physical engine method.
    internal sealed class WaterfallDrive
    {
        private readonly Func<bool> overridden;
        private readonly Func<float> value;
        private readonly Action<bool> enable;
        private readonly Action<float> set;
        private readonly Action<string, float> wake;
        private readonly float original;
        private bool held;
        private float last;

        private WaterfallDrive(object module, object control)
        {
            var type = control.GetType();
            overridden = (Func<bool>)Delegate.CreateDelegate(typeof(Func<bool>), control, type.GetMethod("get_overridden"));
            value = (Func<float>)Delegate.CreateDelegate(typeof(Func<float>), control, type.GetMethod("get_overrideValue"));
            enable = (Action<bool>)Delegate.CreateDelegate(typeof(Action<bool>), control, type.GetMethod("set_overridden"));
            set = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), control, type.GetMethod("set_overrideValue"));
            wake = (Action<string, float>)Delegate.CreateDelegate(typeof(Action<string, float>), module,
                module.GetType().GetMethod("SetControllerValue", new[] {typeof(string), typeof(float)}));
            original = value();
        }

        internal static WaterfallDrive Bind(object module, string expectedId)
        {
            if (module == null) return null;
            var type = module.GetType();
            if (type.FullName != "Waterfall.ModuleWaterfallFX" ||
                type.GetField("moduleID")?.GetValue(module) as string != expectedId) return null;
            try
            {
                object control = type.GetMethod("FindController", new[] {typeof(string)})?.Invoke(module, new object[]{"throttle"});
                if (control?.GetType().FullName != "Waterfall.ThrottleController") return null;
                var values = control.GetType().GetMethod("Get", Type.EmptyTypes)?.Invoke(control, null) as float[];
                if (values == null || values.Length != 1) return null;
                var drive = new WaterfallDrive(module, control);
                return drive.overridden() ? null : drive;
            }
            catch (ArgumentException) { return null; }
            catch (TargetInvocationException) { return null; }
        }

        // Respect an external editor or another mod taking over the controller.
        private bool Ours => held && overridden() && value() == last;

        internal bool Show(float throttle)
        {
            if (!(throttle > 0 && throttle <= 1) || (held ? !Ours : overridden())) return false;
            last = throttle;
            set(throttle);
            if (!held) enable(true);
            held = true;
            return true;
        }

        internal void Release()
        {
            if (Ours)
            {
                wake("throttle", 0f);
                enable(false);
                set(original);
            }
            held = false;
        }
    }
}
