using System;
using System.IO;

namespace Nsp.Time
{
    // KSP serializes a node as absolute UT plus DeltaV in the node's orbital frame.
    // Never convert it to world-space thrust, or stream orbit samples from the pilot.
    internal sealed class ManeuverWire
    {
        internal const string Channel="NSP.Plan.1";
        internal const byte Open=1, Set=2, State=3, Refused=4, Error=5, Check=6;
        internal const int MaxNodes=64;
        private const int Header=1+16+4*8+4+4+1;
        internal const int MaxBytes=Header+MaxNodes*32;

        internal struct Node
        {
            internal double UT, X, Y, Z;
            internal Node(double time,double x,double y,double z) { UT=time; X=x; Y=y; Z=z; }
            // Range comparisons also reject infinities and NaN.
            internal bool Valid => UT>=0 && UT<=1e14 && Math.Abs(X)<=1e8 &&
                Math.Abs(Y)<=1e8 && Math.Abs(Z)<=1e8;
        }
        internal static readonly Node[] None = new Node[0];
        internal byte Op;
        internal long Session, Visit, Seq, Revision;
        internal Guid Vessel;
        internal int Target=-1, Patches;
        internal Node[] Nodes=None;

        internal bool Valid()
        {
            if(Session<=0 || Vessel==Guid.Empty || Visit<=0 || Seq<0 || Revision<0 ||
               Target < -1 || Target > 65535 || Patches<0 || Patches>128 ||
               Nodes==null || Nodes.Length>MaxNodes) return false;
            if(Nodes.Length==0 && (Patches!=0 || Target!=-1)) return false;
            if(Revision==0 && Op!=Set && Nodes.Length!=0) return false;
            double previous=0;
            foreach(var node in Nodes)
            {
                if(!node.Valid || node.UT<previous) return false;
                previous=node.UT;
            }
            switch(Op)
            {
                case Open: case Check: return Seq==0 && Nodes.Length==0;
                case Set: case Refused: return Seq>0;
                case State: return true;
                case Error: return Nodes.Length==0;
                default: return false;
            }
        }

        internal bool SamePlan(ManeuverWire other)
        {
            if(other==null || Target!=other.Target || Patches!=other.Patches ||
               Nodes.Length!=other.Nodes.Length) return false;
            for(int i=0;i<Nodes.Length;i++)
            {
                var a=Nodes[i]; var b=other.Nodes[i];
                if(a.UT!=b.UT || a.X!=b.X || a.Y!=b.Y || a.Z!=b.Z) return false;
            }
            return true;
        }

        internal byte[] Encode()
        {
            if(!Valid()) throw new InvalidDataException("Invalid flight plan");
            using(var output=new MemoryStream(Header+Nodes.Length*32))
            using(var writer=new BinaryWriter(output))
            {
                writer.Write(Op); writer.Write(Vessel.ToByteArray()); writer.Write(Session);
                writer.Write(Visit); writer.Write(Seq); writer.Write(Revision);
                writer.Write(Target); writer.Write(Patches); writer.Write((byte)Nodes.Length);
                foreach(var n in Nodes)
                {
                    writer.Write(n.UT); writer.Write(n.X); writer.Write(n.Y); writer.Write(n.Z);
                }
                return output.ToArray();
            }
        }

        internal static ManeuverWire Read(byte[] bytes,int count)
        {
            if(bytes==null || count>bytes.Length || count<Header || count>MaxBytes ||
               count!=Header+bytes[Header-1]*32) return null;
            using(var stream=new MemoryStream(bytes,0,count,false))
            using(var r=new BinaryReader(stream))
            {
                var msg=new ManeuverWire { Op=r.ReadByte(), Vessel=new Guid(r.ReadBytes(16)),
                    Session=r.ReadInt64(), Visit=r.ReadInt64(), Seq=r.ReadInt64(),
                    Revision=r.ReadInt64(), Target=r.ReadInt32(), Patches=r.ReadInt32(),
                    Nodes=new Node[r.ReadByte()] };
                for(int i=0;i<msg.Nodes.Length;i++)
                    msg.Nodes[i]=new Node(r.ReadDouble(),r.ReadDouble(),r.ReadDouble(),r.ReadDouble());
                return msg.Valid()?msg:null;
            }
        }
    }
}
