using System;
using System.IO;

namespace Nsp.Editor
{
    public static class CraftMergeTests
    {
        private static int passed;
        private const string Header = "ship = Alpha\nversion = 1.12.5\ndescription = Test\ntype = VAB\n";
        private static string Part(int key,string edges="",string color="white") =>
            "PART\n{\npart = demo_"+key+"\npos = 0,"+key+",0\nrot = 0,0,0,1\n"+edges+
            "MODULE\n{\nname = Paint\ncolor = "+color+"\n}\n}\n";

        private static string Port(int key,string node) =>
            "link = demo_"+key+"\nattN = "+node+",demo_"+key+"_0|1|0\n";

        private static void Check(bool ok,string label)
        {
            if(!ok) throw new Exception(label);
            ++passed;
        }

#if ACTUAL_STORE
        private static void Main(string[] args)
        {
            string dir=args[0];
            int count=0;
            if (Directory.GetFileSystemEntries(dir).Length!=0) throw new Exception("test requires an empty folder");
            foreach(var type in new[]{"VAB","SPH"})
            foreach(var file in Directory.GetFiles(Path.Combine(args[1],type),"*.craft"))
            {
                var live=new WorkshopStore(dir);
                string craft=File.ReadAllText(file);
                Check(live.Commit(live.Revision,craft),"publish");
                long basis=live.Revision;
                var a="ship = Bravo\n"+craft.Substring(craft.IndexOf('\n')+1);
                var b=craft.Replace("description = ","description = Charlie ");
                Check(live.Commit(basis,a) && live.Commit(basis,b),"concurrent writes");
                Check(!live.Commit(basis,a.Replace("Bravo","Conflict")),"same header conflict");
                var restart=new WorkshopStore(dir);
                Check(restart.Revision==basis+2 && restart.Current==live.Current &&
                    restart.Current.Contains("ship = Bravo") && restart.Current.Contains("description = Charlie "),
                    "reload lost revision");
                Check(!restart.Commit(basis,craft),"stale session");
                Check(restart.Commit(restart.Revision,"") && new WorkshopStore(dir).Current=="","clear persisted");
                ++count;
            }
            Check(count>0,"no samples");
            Console.WriteLine($"PASS T08 WorkshopStore .NET 6 checks={passed}, local examples={count}");
        }
#endif
        public static void Run(string ships)
        {
            passed=0;
            string a=Header+Part(1), top=Port(2,"top"), bottom=Port(3,"bottom");
            string b=Header+Part(1,top)+Part(2);
            string c=Header+Part(1,bottom)+Part(3);
            string both=Header+Part(1,top+bottom)+Part(2)+Part(3);
            Check(CraftMerge.Valid(""),"empty workshop");
            Check(!CraftMerge.Valid(null) && !CraftMerge.Valid(" \n"),"invalid empty");
            Check(CraftMerge.Valid(a) && CraftMerge.Valid(b) && CraftMerge.Valid(c),"input fixtures");
            Check(CraftMerge.TryMerge("","",a,out var m) && m==a,"new ship");
            Check(!CraftMerge.TryMerge("",a,b,out m),"simultaneous new roots");
            Check(CraftMerge.TryMerge(a,a,"",out m) && m=="","clear");
            Check(!CraftMerge.TryMerge(a,b,"",out m),"clear vs changed");
            Check(CraftMerge.TryMerge(a,b,b,out m) && m==b,"duplicate edit");
            Check(CraftMerge.TryMerge(a,b,a,out m) && m==b,"late unchanged");
            Check(CraftMerge.TryMerge(a,b,c,out m) && m.Contains(top.Trim()) && m.Contains(bottom.Trim()) &&
                m.Contains("part = demo_2") && m.Contains("part = demo_3"),"two ports");
            Check(CraftMerge.TryMerge(a,c,b,out m) && CraftMerge.Valid(m),"reversed arrival");
            Check(!CraftMerge.TryMerge(a,b,c.Replace("bottom","top"),out m),"same port");
            Check(!CraftMerge.TryMerge(a,b,c.Replace("demo_3","demo_2"),out m),"same new craftID");
            string red=both.Replace(Part(2),Part(2,"","red"));
            string blue=both.Replace(Part(3),Part(3,"","blue"));
            Check(CraftMerge.TryMerge(both,red,blue,out m) && m.Contains("red") && m.Contains("blue"),"independent modules");
            Check(!CraftMerge.TryMerge(both,red,red.Replace("red","green"),out m),"conflicting modules");
            Check(CraftMerge.TryMerge(both,b,red,out m) && m.Contains("red") && !m.Contains("demo_3"),"unrelated delete");
            Check(!CraftMerge.TryMerge(both,b,blue,out m),"delete vs edit");
            Check(CraftMerge.TryMerge(both,b,c,out m) && !m.Contains("link ="),"two separate deletions");
            Check(CraftMerge.TryMerge(both,both.Replace("Alpha","Beta"),both.Replace("Test","Delta"),out m) &&
                m.Contains("Beta") && m.Contains("Delta"),"name and description");
            Check(!CraftMerge.TryMerge(a,a.Replace("Alpha","X"),a.Replace("Alpha","Y"),out m),"same metadata");
            Check(!CraftMerge.TryMerge(a,b,Header+Part(5),out m),"replace vs attach");
            Check(!CraftMerge.Valid(Header+Part(1)+Part(1)),"duplicate part");
            Check(!CraftMerge.Valid(Header+Part(1)+Part(2)),"orphan");
            Check(!CraftMerge.Valid(Header+Part(1,top+Port(3,"top"))+Part(2)+Part(3)),"duplicate port");
            Check(!CraftMerge.Valid(Header+Part(1,top)),"missing child");
            Check(!CraftMerge.Valid(Header+Part(1,"srfN = srfAttach,demo_2\n")),"missing surface target");
            Check(!CraftMerge.Valid(Header+Part(1,"sym = demo_2\n")),"missing symmetric part");
            Check(!CraftMerge.Valid(Header+Part(1)+Part(2,"link = demo_3\n")+Part(3,"link = demo_2\n")),"disconnected cycle");
            Check(!CraftMerge.Valid(Header+Part(1,top)+Part(2,"link = demo_1\n")),"root cycle");
            Check(!CraftMerge.Valid(a.Replace("0,1,0","0,NaN,0")),"nonfinite position");
            Check(!CraftMerge.Valid(a.Replace("0,0,0,1","0,0,0,0")),"invalid rotation");
            Check(!CraftMerge.Valid(a+"}\n") && !CraftMerge.Valid(a.TrimEnd().TrimEnd('}')),"truncated tree");
            Check(!CraftMerge.Valid(a.Replace("Alpha",new string('X',2*1024*1024))),"over limit");
            Check(!CraftMerge.Valid(a.Replace("Alpha","\ud800")),"invalid UTF-8 input");
            Check(!CraftMerge.TryMerge(a,a,"broken",out m) && m==null,"invalid fresh edit");

            string size=a.Replace("type = VAB","type = VAB\nsize = 1,2,3");
            Check(CraftMerge.TryMerge(size,b.Replace(Header,Header+"size = 2,3,4\n"),
                c.Replace(Header,Header+"size = 1,2,5\n"),out m) && CraftMerge.Valid(m),"derived size");
            Check(!CraftMerge.Valid(b.Replace("pos = ","persistentId = 9\npos = ")),"duplicated persistentId");
            Check(!CraftMerge.TryMerge(a,b,c.Replace("demo_3","demo_2").Replace("0,3,0","0,2,0"),out m),
                "same part key on different mounts");
            int samples=0;
            if(!string.IsNullOrEmpty(ships))
            {
                foreach(var type in new[]{"VAB","SPH"})
                foreach(var file in Directory.GetFiles(Path.Combine(ships,type),"*.craft"))
                {
                    string craft=File.ReadAllText(file);
                    Check(CraftMerge.Valid(craft),"invalid local example "+Path.GetFileName(file));
                    string renamed="ship = QA\n"+craft.Substring(craft.IndexOf('\n')+1);
                    Check(CraftMerge.TryMerge(craft,renamed,craft.Replace("description = ","description = Merged "),out m)
                        && CraftMerge.Valid(m) && m.Contains("ship = QA") && m.Contains("description = Merged "),
                        "failed example merge "+Path.GetFileName(file));
                    ++samples;
                }
                Check(samples>0,"empty local corpus");
            }
            Console.WriteLine($"PASS T08 CraftMerge checks={passed}, local examples={samples}");
        }
    }
}
