using System;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace Nsp.Editor
{
    // Transient cursor and floating subtrees never enter the craft history.
    // Same authenticated, ordered channel as edits to avoid resurrecting a
    // detached part after receiving the edit that commits its new position.
    internal sealed class WorkshopPointer
    {
        internal const byte Marker=201;
        internal const int MaxRoots=8;
        internal long Session, Visit, Seq, Revision;
        internal string Author="";
        internal float X,Y, HitX,HitY,HitZ;
        internal bool Anchored;
        internal Pose[] Roots=Array.Empty<Pose>();

        internal struct Pose
        {
            internal uint Id;
            internal string Part;
            internal float X,Y,Z, Qx,Qy,Qz,Qw;
            internal bool Valid()
            {
                double n=Qx*Qx+Qy*Qy+Qz*Qz+Qw*Qw;
                return !string.IsNullOrEmpty(Part) && Part.Length<=128 && Safe(Part) &&
                    Location(X,Y,Z) && n>.98 && n<1.02;
            }
        }
        private static readonly UTF8Encoding Utf8=new UTF8Encoding(false,true);
        private static bool Location(float x,float y,float z) =>
            Math.Abs(x)<10000 && Math.Abs(y)<10000 && Math.Abs(z)<10000;
        private static bool Safe(string value)
        {
            foreach(char c in value)
                if(char.IsControl(c) || c=='<' || c=='>') return false;
            return true;
        }
        private bool Valid()
        {
            if (Session<=0 || Visit<=0 || Seq<=0 || Revision<=0 ||
                !(X>=0 && X<=1 && Y>=0 && Y<=1) || !Location(HitX,HitY,HitZ) ||
                Author==null || Author.Length>40 || !Safe(Author) ||
                Roots==null || Roots.Length>MaxRoots) return false;
            foreach(var p in Roots) if(!p.Valid()) return false;
            return true;
        }
        internal byte[] Encode()
        {
            if (!Valid()) return null;
            using(var stream=new MemoryStream())
            using(var w=new BinaryWriter(stream,Utf8))
            {
                w.Write(Marker);
                w.Write(Session); w.Write(Visit); w.Write(Seq); w.Write(Revision);
                w.Write(Author); w.Write(X); w.Write(Y);
                w.Write(Anchored);
                if(Anchored){ w.Write(HitX); w.Write(HitY); w.Write(HitZ); }
                w.Write((byte)Roots.Length);
                foreach(var p in Roots)
                {
                    w.Write(p.Id); w.Write(p.Part);
                    w.Write(p.X); w.Write(p.Y); w.Write(p.Z);
                    w.Write(p.Qx); w.Write(p.Qy); w.Write(p.Qz); w.Write(p.Qw);
                }
                return stream.ToArray();
            }
        }
        internal static bool Matches(byte[] data,int n) => n>0 && data!=null && data.Length>0 && data[0]==Marker;
        internal static WorkshopPointer Read(byte[] data,int n)
        {
            if (!Matches(data,n) || n>data.Length || n>4096) return null;
            try
            {
                using(var stream=new MemoryStream(data,0,n,false))
                using(var r=new BinaryReader(stream,Utf8))
                {
                    r.ReadByte();
                    var p=new WorkshopPointer { Session=r.ReadInt64(), Visit=r.ReadInt64(),
                        Seq=r.ReadInt64(), Revision=r.ReadInt64(), Author=r.ReadString(),
                        X=r.ReadSingle(),Y=r.ReadSingle(), Anchored=r.ReadBoolean() };
                    if (p.Anchored) { p.HitX=r.ReadSingle(); p.HitY=r.ReadSingle(); p.HitZ=r.ReadSingle(); }
                    byte count=r.ReadByte();
                    if(count>MaxRoots) return null;
                    p.Roots=new Pose[count];
                    for(int i=0;i<count;i++)
                        p.Roots[i]=new Pose{Id=r.ReadUInt32(),Part=r.ReadString(),
                            X=r.ReadSingle(),Y=r.ReadSingle(),Z=r.ReadSingle(),Qx=r.ReadSingle(),
                            Qy=r.ReadSingle(),Qz=r.ReadSingle(),Qw=r.ReadSingle()};
                    return stream.Position==n && p.Valid() ? p : null;
                }
            }
            catch(Exception ex) when(ex is IOException || ex is FormatException || ex is ArgumentException)
            { return null; }
        }
    }

    // One shared project across buildings. Private editors never subscribe.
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
