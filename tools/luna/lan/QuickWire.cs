using System;
using System.IO;

namespace Nsp.Time
{
    internal static class QuickWire
    {
        internal const string Channel = "NSP.Global.1";
        internal const byte Save=1, Load=2, PrepareSave=3, PrepareLoad=4,
            Ready=5, Refuse=6, Saved=7, Loading=8, Failed=9, Denied=10, Busy=11;

        internal static byte[] Encode(byte op,long session,long token)
        {
            if (op < Save || op > Busy || session <= 0 || token <= 0)
                throw new InvalidDataException("Invalid global save message");
            var bytes = new byte[17];
            bytes[0] = op;
            Buffer.BlockCopy(BitConverter.GetBytes(session),0,bytes,1,8);
            Buffer.BlockCopy(BitConverter.GetBytes(token),0,bytes,9,8);
            return bytes;
        }

        internal static bool TryRead(byte[] data,int count,out byte op,out long session,out long token)
        {
            op=0; session=token=0;
            if (data == null || count != 17 || data.Length < count) return false;
            op=data[0]; session=BitConverter.ToInt64(data,1); token=BitConverter.ToInt64(data,9);
            return op >= Save && op <= Busy && session > 0 && token > 0;
        }
    }
}
