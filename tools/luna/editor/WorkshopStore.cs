using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Security.Cryptography;

namespace Nsp.Editor
{
    // Only accessed under the session gate. The history exists solely to rebase
    // simultaneous edits. The persisted head is included in global F5 and F9.
    internal sealed class WorkshopStore
    {
        private const string Filename="NSP-Workshop.bin";
        private readonly string path;
        private readonly SortedDictionary<long,string> history=new SortedDictionary<long,string>();
        private long oldest;
        private int chars;
        internal long Revision { get; private set; }
        internal string Current { get; private set; }
        internal WorkshopStore(string universe)
        {
            path=Path.Combine(universe,Filename);
            if(!Directory.Exists(universe)) throw new DirectoryNotFoundException();
            if(!File.Exists(path)) { Remember(1,""); return; }
            if((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0 ||
                new FileInfo(path).Length>WorkshopWire.Limit+8192+32) throw new InvalidDataException();
            byte[] file=File.ReadAllBytes(path);
            if(file.Length<=32) throw new InvalidDataException();
            int count=file.Length-32;
            var digest=SHA256.HashData(file.AsSpan(0,count));
            if(!digest.AsSpan().SequenceEqual(file.AsSpan(count))) throw new InvalidDataException();
            var state=WorkshopWire.Read(file,count);
            if(state==null || state.Op!=WorkshopWire.State || !CraftMerge.Valid(state.Craft))
                throw new InvalidDataException("Invalid shared craft");
            Remember(state.Revision,state.Craft);
        }

        private void Remember(long revision,string craft)
        {
            if(history.Count==0) oldest=revision;
            history.Add(revision,craft);
            Revision=revision; Current=craft; chars+=craft.Length;
            while(history.Count>64 || (history.Count>1 && chars>8*1024*1024))
            {
                chars-=history[oldest].Length;
                history.Remove(oldest++);
            }
        }

        internal bool Commit(long basis,string text)
        {
            if(!history.TryGetValue(basis,out var original) || text==null ||
               Encoding.UTF8.GetByteCount(text)>WorkshopWire.Limit || !CraftMerge.Valid(text)) return false;
            if(text==Current || text==original) return true;
            if(basis!=Revision)
            {
                if(!CraftMerge.TryMerge(original,Current,text,out var merged) || !CraftMerge.Valid(merged)) return false;
                text=merged;
            }
            if(Current==text) return true;
            var rev=checked(Revision+1);
            var packet=new WorkshopWire(WorkshopWire.State,1,1,0,rev,text).Encode();
            var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {
                f.Write(packet,0,packet.Length);
                f.Write(SHA256.HashData(packet),0,32);
                f.Flush(true);
            }
            if(File.Exists(path)) File.Replace(tmp,path,null); else File.Move(tmp,path);
            Remember(rev,text);
            return true;
        }
    }
}
