using System;
using System.IO;
using System.Text;

namespace Nsp.Time
{
    internal sealed class LandingWire
    {
        internal const string Channel="NSP.Stage.1";
        internal const byte Freeze=1, Land=2, Committed=3, Denied=4, Check=5, Eligible=6;
        internal const int Limit=1024*1024;
        internal byte Op;
        internal long Session,Token;
        internal Guid Primary,Booster;
        internal string Vessel;
        private static readonly Encoding Text=new UTF8Encoding(false,true);
        internal byte[] Encode()
        {
            using(var s=new MemoryStream())
            using(var w=new BinaryWriter(s))
            {
                w.Write(Op); w.Write(Session); w.Write(Token);
                w.Write(Primary.ToByteArray()); w.Write(Booster.ToByteArray());
                if(Op==Land) w.Write(Text.GetBytes(Vessel));
                if(s.Length>Limit) throw new InvalidDataException("Stage exceeds limit");
                return s.ToArray();
            }
        }
        internal static LandingWire Read(byte[] data,int count)
        {
            const int size=49;
            if (data==null || count<size || count>Limit || count>data.Length) return null;
            try
            {
                using (var r=new BinaryReader(new MemoryStream(data,0,count,false)))
                {
                    var m=new LandingWire { Op=r.ReadByte(),Session=r.ReadInt64(),Token=r.ReadInt64(),
                        Primary=new Guid(r.ReadBytes(16)),Booster=new Guid(r.ReadBytes(16)) };
                    if (m.Session<=0 || m.Token<=0 || m.Booster==Guid.Empty || m.Primary==Guid.Empty ||
                        m.Primary==m.Booster || m.Op<Freeze || m.Op>Eligible || (m.Op==Land)!=(count>size)) return null;
                    if (m.Op==Land) m.Vessel=Text.GetString(data,size,count-size);
                    return m;
                }
            }
            catch(ArgumentException) { return null; }
        }
    }
}
