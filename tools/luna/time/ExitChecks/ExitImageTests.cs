using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using LunaConfigNode.CfgNode;
using Vessel = Server.System.Vessel.Classes.Vessel;
using Tank = Nsp.Time.FuelState.Tank;

namespace Nsp.Time
{
    public static class ExitImageTests
    {
        private const string Ec = "ElectricCharge";
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private static int count;
        private static double Number(string value) => double.Parse(value, Inv);
        private static string Text(ConfigNode n,string key) => n.GetValues(key).Single().Value;
        private static void Check(bool ok,string what)
        {
            if (!ok) throw new Exception(what);
            count++;
        }

        private static FuelState Clone(FuelState state)
        {
            var bytes=state.Encode();
            return FuelState.Parse(bytes,bytes.Length,true);
        }

        // Exit receipts include exact EC by part, with total LF in the freeze
        // line. Non-EC amounts come from the file and must match the flight
        // trace to nine decimals. The original packet is not reconstructed.
        private static FuelState Receipt(Match m,string[] host,string net,Vessel original)
        {
            // The receipt omits Released and Revision. These synthetic values
            // exercise image preparation only, never authority or freshness.
            var f=new FuelState {Vessel=Guid.ParseExact(m.Groups[1].Value,"N"),
                Session=long.Parse(m.Groups[2].Value,Inv), Seq=long.Parse(m.Groups[3].Value,Inv),
                Ut=Number(m.Groups[4].Value),Final=true,Transfer=-1,Released=1,Revision=1};
            var ec=m.Groups[5].Value.Split(',').Select(t=>t.Split('/')).ToDictionary(t=>uint.Parse(t[0],Inv));
            var line=host.Single(l=>l.Contains($"fuel freeze transfer=-1 seq={f.Seq} ut=") &&
                Math.Abs(Number(Regex.Match(l,@" ut=(\S+)").Groups[1].Value)-f.Ut)<.000001);
            Check(host.Count(l=>l.EndsWith($"voluntary departure session={f.Session}"))==1,"departure");
            var last=Directory.GetFiles(Path.Combine(net,"traces"),"T-*.log")
                .SelectMany(path=>File.ReadLines(path)).Where(l=>l.Contains(" CRAFT ") && l.Contains($"id={f.Vessel:N} ") &&
                    l.Contains(" spec=False ") && Regex.IsMatch(l,@" own=(\S+) upd=\1 "))
                .OrderBy(l=>Number(l.Split(' ')[2])).Last();
            double age=f.Ut-Number(last.Split(' ')[2]);
            Check(age>=-.000001 && age<.5,"recent inventory");
            var amounts=Regex.Match(last,@" tanks=(\S+)").Groups[1].Value.Split(',').Select(t=>t.Split('/'))
                .ToDictionary(t=>(uint.Parse(t[0],Inv),t[1]), t=>Number(t[2]));
            var tanks=new List<Tank>();
            foreach(var part in new ConfigNode(original.ToString()).GetNodes("PART"))
            {
                uint uid=uint.Parse(Text(part.Value,"uid"),Inv);
                foreach(var resource in part.Value.GetNodes("RESOURCE"))
                {
                    var node=resource.Value;
                    var t=new Tank {Part=uid,Name=Text(node,"name"),Amount=Number(Text(node,"amount")),
                        Capacity=Number(Text(node,"maxAmount"))};
                    Check(amounts.Remove((t.Part,t.Name),out var observed),"missing trace entry");
                    if(t.Name==Ec)
                    {
                        Check(ec.Remove(uid,out var battery) && Number(battery[2])==t.Capacity,"receipt UID and capacity");
                        t.Amount=Number(battery[1]);
                    }
                    else Check(Math.Abs(t.Amount-observed)<.00000000051,"unconfirmed propellant");
                    tanks.Add(t);
                }
            }
            f.Tanks=tanks.ToArray();
            Check(tanks.Count(t=>t.Name==Ec)==2 && tanks.Any(t=>t.Name==Ec && t.Capacity==1000) &&
                tanks.Count(t=>t.Name=="Oxidizer")==tanks.Count(t=>t.Name=="LiquidFuel") &&
                tanks.All(t=>t.Name==Ec || t.Name=="Oxidizer" || t.Name=="LiquidFuel"),"unexpected fixture layout");
            Check(ec.Count==0 && amounts.Count==0 && f.Tanks.Length==int.Parse(Regex.Match(line,@"tanks=(\d+)").Groups[1].Value,Inv),"complete manifest");
            Check(f.Total("LiquidFuel")==Number(Regex.Match(line,@"LF=(\S+)").Groups[1].Value),"exact liquid fuel");
            return Clone(f);
        }

        private static void Decline(Vessel original, FuelState state, string label, Action<FuelState> change)
        {
            string before=original.ToString();
            var f=Clone(state);
            change(f);
            try {Check(ExitImage.Prepare(state.Vessel,original,f)==null,"accepted "+label);}
            catch(InvalidDataException) { count++; }
            Check(original.ToString()==before,"original changed after "+label);
        }

        private static void Run(Vessel original,FuelState f)
        {
            var before=original.ToString();
            var bytes=f.Encode();
            var copy=ExitImage.Prepare(f.Vessel,original,f);
            var expected=copy.ToString();
            var restored=new Vessel(expected);
            foreach(var t in f.Tanks.Where(t=>t.Name==Ec))
            {
                var old=Text(original.GetPart(t.Part).Resources.GetSingle(Ec).Value,"amount");
                var node=restored.GetPart(t.Part).Resources.GetSingle(Ec).Value;
                Check(Number(Text(node,"amount"))==t.Amount,"receipt amount by UID");
                node.UpdateValue("amount",old);
            }
            Check(restored.ToString()==before,"only authorized EC may change");
            Check(!ReferenceEquals(original,copy) && !ReferenceEquals(original.Orbit,copy.Orbit) &&
                !ReferenceEquals(original.Fields,copy.Fields) && !ReferenceEquals(original.CtrlState,copy.CtrlState) &&
                !ReferenceEquals(original.FlightPlan,copy.FlightPlan),"detached vessel");
            Check(before==original.ToString() && bytes.SequenceEqual(f.Encode()),"input unchanged");
            Check(ExitImage.Prepare(f.Vessel,copy,f).ToString()==expected,"idempotent");
            var reversed=Clone(f);Array.Reverse(reversed.Tanks);
            Check(ExitImage.Prepare(f.Vessel,original,reversed).ToString()==expected,"order independent");
            foreach(var t in f.Tanks)
            {
                var part=copy.GetPart(t.Part);
                var node=part.Resources.GetSingle(t.Name).Value;
                Check(!ReferenceEquals(original.GetPart(t.Part),part) &&
                    !ReferenceEquals(original.GetPart(t.Part).Resources.GetSingle(t.Name).Value,node),"isolated resources");
                Check(Number(Text(node,"amount"))==t.Amount,"exact amount");
                node.UpdateValue("amount","0");
            }
            Check(before==original.ToString(),"no alias on mutation");

            Decline(original,f,"foreign vessel",s=>s.Vessel=Guid.Empty);
            Decline(original,f,"nonfinal",s=>s.Final=false);
            Decline(original,f,"incoming",s=>s.Transfer=0);
            Decline(original,f,"emergency",s=>s.Transfer=2);
            Decline(original,f,"missing receipt",s=>s.Released=0);
            Decline(original,f,"no session",s=>s.Session=0);
            Decline(original,f,"no sequence",s=>s.Seq=0);
            Decline(original,f,"revision",s=>s.Revision=-1);
            Decline(original,f,"time",s=>s.Ut=double.NaN);
            Decline(original,f,"time infinity",s=>s.Ut=double.PositiveInfinity);
            Decline(original,f,"null tanks",s=>s.Tanks=null);
            Decline(original,f,"null tank",s=>s.Tanks[0]=null);
            Decline(original,f,"too many",s=>s.Tanks=new Tank[FuelState.MaxTanks+1]);
            Decline(original,f,"missing name",s=>s.Tanks[0].Name=null);
            Decline(original,f,"missing fuel",s=>s.Tanks=s.Tanks.Where(t=>t.Name!="Oxidizer").ToArray());
            Decline(original,f,"missing battery",s=>s.Tanks=s.Tanks.Where(t=>t.Name!=Ec).ToArray());
            Decline(original,f,"empty",s=>s.Tanks=Array.Empty<Tank>());
            Decline(original,f,"duplicate",s=>s.Tanks=s.Tanks.Append(s.Tanks[0]).ToArray());
            Decline(original,f,"unknown UID",s=>s.Tanks.First(t=>t.Name==Ec).Part=1);
            Decline(original,f,"extra tank",s=>s.Tanks=s.Tanks.Append(new Tank{Part=1,Name=Ec,Amount=1,Capacity=3}).ToArray());
            Decline(original,f,"optional fuel",s=>s.Tanks[0].Name="Kerosene");
            Decline(original,f,"unknown resource",s=>s.Tanks[0].Name="IntakeAir");
            Decline(original,f,"missing UID",s=>s.Tanks[0].Part=0);
            Decline(original,f,"invalid cell",s=>s.Tanks.First(t=>t.Name==Ec).Amount=double.NaN);
            Decline(original,f,"negative",s=>s.Tanks[0].Amount=-1);
            Decline(original,f,"overfull",s=>s.Tanks[0].Amount=s.Tanks[0].Capacity+1);
            Decline(original,f,"capacity",s=>s.Tanks.First(t=>t.Name==Ec).Capacity+=1);
            Decline(original,f,"infinite",s=>s.Tanks[0].Capacity=double.PositiveInfinity);
            Decline(original,f,"LF changed by one ULP",s=>{
                var t=s.Tanks.First(x=>x.Name=="LiquidFuel");t.Amount=Math.BitIncrement(t.Amount);});
            Decline(original,f,"oxidizer",s=>s.Tanks.First(t=>t.Name=="Oxidizer").Amount-=.001);
            if(f.Tanks.Length==6)
                Decline(original,f,"equal total different distribution",s=>{
                    var tanks=s.Tanks.Where(t=>t.Name=="LiquidFuel").ToArray();
                    tanks[0].Amount+=1;tanks[1].Amount-=1;});
            var replacement=new Vessel(before.Replace("name = Oxidizer","name = XenonGas"));
            Decline(replacement,f,"changed resource",s=>{});
            var altered=new Vessel(before.Replace("name = Oxidizer","name = IntakeAir"));
            Decline(altered,f,"unreported resource",s=>s.Tanks=s.Tanks.Where(t=>t.Name!="Oxidizer").ToArray());
            var badId=new Vessel(before.Replace(f.Vessel.ToString("N"),Guid.Empty.ToString("N")));
            Decline(badId,f,"wrong server UID",s=>{});
            var malformed=new Vessel(before.Replace("maxAmount = 1000","maxAmount = NaN"));
            Decline(malformed,f,"invalid server capacity",s=>{});
            var badRoot=new Vessel(before.Replace("root = 0","root = 9999"));
            Decline(badRoot,f,"invalid root",s=>{});
            var charge=f.Tanks.First(t=>t.Capacity==1000 && t.Name==Ec);
            var amount=Text(original.GetPart(charge.Part).Resources.GetSingle(Ec).Value,"amount");
            var badAmount=new Vessel(before.Replace("amount = "+amount,"amount = 1001"));
            Decline(badAmount,f,"invalid server quantity",s=>{});
            var duplicate=new Vessel(before.Replace("amount = "+amount,"amount = "+amount+"\n\t\tamount = 1"));
            Decline(duplicate,f,"duplicate server field",s=>{});
            var missing=new Vessel(before.Replace("amount = "+amount,"missing = "+amount));
            Decline(missing,f,"missing server amount",s=>{});
            foreach(var candidate in new[]{"SolidFuel","XenonGas","MonoPropellant"})
            {
                var alternate=new Vessel(before.Replace("name = Oxidizer","name = "+candidate));
                var adjusted=Clone(f);
                foreach(var t in adjusted.Tanks.Where(t=>t.Name=="Oxidizer"))t.Name=candidate;
                var prepared=ExitImage.Prepare(f.Vessel,alternate,adjusted);
                Check(prepared.ToString()==expected.Replace("name = Oxidizer","name = "+candidate),"stock "+candidate);
            }
            foreach(bool full in new[]{false,true})
            {
                var boundary=Clone(f);
                foreach(var t in boundary.Tanks.Where(t=>t.Name==Ec))t.Amount=full?t.Capacity:0;
                var prepared=ExitImage.Prepare(f.Vessel,original,boundary);
                foreach(var t in boundary.Tanks.Where(t=>t.Name==Ec))
                    Check(Number(Text(prepared.GetPart(t.Part).Resources.GetSingle(Ec).Value,"amount"))==t.Amount,"battery limit");
            }
            Check(original.ToString()==before,"original remained intact");
        }

        public static int Main(string[] args)
        {
            CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo("pt-BR");
            var net=args.Single();
            var host=File.ReadAllLines(Path.Combine(net,"host-out.log"));
            var receipts=host.Select(l=>Regex.Match(l,@"fuel exit vessel=([a-f0-9]{32}) session=(\d+) seq=(\d+) ut=(\S+) batteries=(\S+)")).Where(m=>m.Success).ToArray();
            Check(receipts.Length==2 && receipts.Select(m=>m.Groups[1].Value).Distinct().Count()==2,
                  "two distinct authorized exits expected");
            var layouts=new List<int>();
            foreach(var m in receipts)
            {
                var id=Guid.ParseExact(m.Groups[1].Value,"N");
                var original=new Vessel(File.ReadAllText(Path.Combine(net,"LMPServer","Universe","Vessels",id+".txt")));
                var sample=Receipt(m,host,net,original);
                Run(original,sample);
                layouts.Add(sample.Tanks.Length);
                Console.WriteLine($"PASS {sample.Tanks.Length} tanks, exact battery balances");
            }
            Check(layouts.OrderBy(n=>n).SequenceEqual(new[]{4,6}),"expected a four-tank and a six-tank vessel");
            Console.WriteLine($"OK {count} assertions, .NET {Environment.Version}, {typeof(Vessel).Assembly.GetName().Name}");
            return 0;
        }
    }
}
