using System;

namespace Nsp.Time
{
    // Dedicated channel. Only the owner of the authenticated session can use a reservation.
    internal static class FmrsWire
    {
        internal const string Channel = "NSP.FMRS.1";
        internal const byte Reserve=1, Start=2, Release=3, Reserved=4, Active=5, Released=6, Refused=7;
        internal static byte[] Encode(byte op, long session, long token)
        {
            if (op < Reserve || op > Refused || session <= 0 || token <= 0)
                throw new ArgumentException("Invalid FMRS request");
            var bytes = new byte[17];
            bytes[0] = op;
            Buffer.BlockCopy(BitConverter.GetBytes(session),0,bytes,1,8);
            Buffer.BlockCopy(BitConverter.GetBytes(token),0,bytes,9,8);
            return bytes;
        }

        internal static bool TryRead(byte[] data, int count, out byte op, out long session, out long token)
        {
            op=0; session=token=0;
            if (data == null || count != 17 || data.Length < count) return false;
            op=data[0]; session=BitConverter.ToInt64(data,1); token=BitConverter.ToInt64(data,9);
            return op>=Reserve && op<=Refused && session>0 && token>0;
        }
    }
}
