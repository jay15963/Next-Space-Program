using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Nsp.Editor
{
    // One project for the whole Sandbox. Neither player nor building is a key.
    internal sealed class WorkshopWire
    {
        internal const string Channel="NSP.Editor.1";
        internal const byte Join=1, Leave=2, Edit=3, State=4, Conflict=5, Error=6, Seen=7;
        internal const int Limit=2*1024*1024;
        private const int Header=1+4*8+4;
        private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        internal byte Op;
        internal long Session, Visit, Seq, Revision;
        internal string Craft;

        internal WorkshopWire(byte op,long session,long visit,long seq,long revision,string craft="")
        {
            Op=op; Session=session; Visit=visit; Seq=seq; Revision=revision; Craft=craft;
        }

        private bool Valid()
        {
            if (Session<=0 || Visit<=0 || Seq<0 || Revision<0 || Craft==null) return false;
            switch(Op)
            {
                case Edit: return Seq>0 && Revision>0;
                case Join: case Leave: return Seq==0 && Revision==0 && Craft.Length==0;
                case Seen: return Seq==0 && Revision>0 && Craft.Length==0;
                case State: case Conflict: return Revision>0;
                case Error: return Craft.Length==0;
                default: return false;
            }
        }

        internal byte[] Encode()
        {
            if (!Valid() || Utf8.GetByteCount(Craft)>Limit) throw new InvalidDataException("Invalid workshop packet");
            byte[] text=Utf8.GetBytes(Craft);
            using (var stream=new MemoryStream())
            using (var w=new BinaryWriter(stream))
            {
                w.Write(Op); w.Write(Session); w.Write(Visit); w.Write(Seq); w.Write(Revision);
                w.Write(text.Length);
                if(text.Length>0)
                    using (var zip=new DeflateStream(stream,CompressionLevel.Fastest,true))
                        zip.Write(text,0,text.Length);
                return stream.ToArray();
            }
        }

        internal static WorkshopWire Read(byte[] data,int count)
        {
            if(data==null || count<Header || count>data.Length || count>Limit+8192) return null;
            try
            {
                using(var stream=new MemoryStream(data,0,count,false))
                using(var r=new BinaryReader(stream))
                {
                    var p=new WorkshopWire(r.ReadByte(),r.ReadInt64(),r.ReadInt64(),r.ReadInt64(),r.ReadInt64());
                    int n=r.ReadInt32();
                    if (n<0 || n>Limit || (n==0)!=(count==Header) || !p.Valid()) return null;
                    if (n!=0)
                    {
                        if(p.Op!=Edit && p.Op!=State && p.Op!=Conflict) return null;
                        using (var zip=new DeflateStream(stream,CompressionMode.Decompress,true))
                        {
                            var text=new byte[n];
                            int got=0;
                            while (got<n)
                            {
                                int chunk=zip.Read(text,got,n-got);
                                if(chunk<=0) return null;
                                got+=chunk;
                            }
                            if(zip.ReadByte()!=-1) return null;
                            p.Craft=Utf8.GetString(text);
                        }
                    }
                    return p.Valid()?p:null;
                }
            }
            catch(Exception e) when(e is IOException || e is InvalidDataException || e is ArgumentException)
            { return null; }
        }
    }
}
