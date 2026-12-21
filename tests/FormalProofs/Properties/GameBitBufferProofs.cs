using CsCheck;
using DiIiS_NA.GameServer.MessageSystem;

namespace FormalProofs.Properties;

public static class GameBitBufferProofs
{
    public static void Run()
    {
        Gen.Select(Gen.Int[1, 32], Gen.Int).Sample((bits, raw) =>
        {
            int mask = bits == 32 ? -1 : (1 << bits) - 1;
            int value = raw & mask;
            var buf = new GameBitBuffer(32);
            buf.WriteInt(bits, value);
            buf.Position = 0;
            int read = buf.ReadInt(bits);
            if (read != value)
                throw new InvalidOperationException($"WriteInt/ReadInt({bits}): wrote 0x{value:X}, read 0x{read:X}");
        }, iter: 500);

        Gen.Select(Gen.Int[1, 32], Gen.UInt).Sample((bits, raw) =>
        {
            uint mask = bits == 32 ? uint.MaxValue : (1u << bits) - 1u;
            uint value = raw & mask;
            var buf = new GameBitBuffer(32);
            buf.WriteUInt(bits, value);
            buf.Position = 0;
            uint read = buf.ReadUInt(bits);
            if (read != value)
                throw new InvalidOperationException($"WriteUInt/ReadUInt({bits}): wrote 0x{value:X}, read 0x{read:X}");
        }, iter: 300);

        Gen.Float.Where(f => !float.IsNaN(f)).Sample(value =>
        {
            var buf = new GameBitBuffer(16);
            buf.WriteFloat32(value);
            buf.Position = 0;
            float read = buf.ReadFloat32();
            if (BitConverter.SingleToInt32Bits(read) != BitConverter.SingleToInt32Bits(value))
                throw new InvalidOperationException($"WriteFloat32/ReadFloat32 mismatch: {value} vs {read}");
        }, iter: 300);

        Gen.Bool.Sample(value =>
        {
            var buf = new GameBitBuffer(8);
            buf.WriteBool(value);
            buf.Position = 0;
            if (buf.ReadBool() != value)
                throw new InvalidOperationException($"WriteBool/ReadBool mismatch: {value}");
        }, iter: 50);

        Gen.String[Gen.Char.AlphaNumeric, 0, 64].Sample(s =>
        {
            var buf = new GameBitBuffer(128);
            buf.WriteCharArray(128, s);
            buf.Position = 0;
            var read = buf.ReadCharArray(128);
            if (read != s)
                throw new InvalidOperationException($"WriteCharArray/ReadCharArray mismatch: '{s}' vs '{read}'");
        }, iter: 200);

        Console.WriteLine("PASS CsCheck GameBitBuffer (1350 round-trip samples)");
    }
}
