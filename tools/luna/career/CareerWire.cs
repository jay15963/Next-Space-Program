using System;
using System.IO;
using System.Text;

namespace Nsp.Career
{
    // Clients may request transfers only. Never deserialize a ledger Entry from the wire.
    internal sealed class CareerWire
    {
        internal const string Channel="NSP.Agency.1";
        internal const byte Balance=1, Transfer=2, Applied=3, Duplicate=4, Refused=5, Busy=6;
        internal byte Op;
        internal long Session;
        internal Guid Generation, Id;
        internal int Revision;
        internal string Agency;
        internal decimal Funds, Science;
        private static readonly Encoding Utf8=new UTF8Encoding(false,true);

        private static bool Amount(decimal n) => n>=0 && n<=1000000000000000m && decimal.Round(n,6)==n;
        private bool Valid() => Op>=Balance && Op<=Busy && Session>0 && Generation!=Guid.Empty &&
            (Op==Balance)==(Id==Guid.Empty) && Revision>=0 && !string.IsNullOrWhiteSpace(Agency) &&
            Agency.Length<=256 && Agency==Agency.Trim() && Amount(Funds) && Amount(Science);

        internal byte[] Encode()
        {
            if (!Valid()) throw new InvalidDataException("Invalid agency message");
            using (var stream=new MemoryStream())
            using (var w=new BinaryWriter(stream,Utf8))
            {
                w.Write(Op); w.Write(Session); w.Write(Generation.ToByteArray()); w.Write(Id.ToByteArray());
                w.Write(Revision); w.Write(Funds); w.Write(Science); w.Write(Utf8.GetBytes(Agency));
                return stream.ToArray();
            }
        }

        internal static CareerWire Read(byte[] data,int count)
        {
            const int header=77;
            if (data==null || count<=header || count>header+768 || data.Length<count) return null;
            try
            {
                using (var r=new BinaryReader(new MemoryStream(data,0,count,false),Utf8))
                {
                    var m=new CareerWire { Op=r.ReadByte(), Session=r.ReadInt64(), Generation=new Guid(r.ReadBytes(16)),
                        Id=new Guid(r.ReadBytes(16)), Revision=r.ReadInt32(), Funds=r.ReadDecimal(), Science=r.ReadDecimal(),
                        Agency=Utf8.GetString(data,header,count-header) };
                    return m.Valid() ? m : null;
                }
            }
            catch (IOException) { return null; }
            catch (ArgumentException) { return null; }
        }
    }
}
