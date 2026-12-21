using DiIiS_NA.Core.Extensions;
using DiIiS_NA.LoginServer.AccountsSystem;
using System;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;

namespace DiIiS_NA.LoginServer.Crypthography
{
	public class SRP6a
	{

		private static readonly SHA256 H = SHA256.Create();

		public Account Account { get; private set; }

		public string IdentitySalt { get; private set; }

		public byte[] SessionKey { get; private set; }

		private readonly BigInteger b;

		private readonly BigInteger B;

		public byte[] LogonChallenge { get; private set; }

		public byte[] LogonProof { get; private set; }

		public SRP6a(Account account)
		{
			this.Account = account;
			this.IdentitySalt = H.ComputeHash(Encoding.ASCII.GetBytes(this.Account.Email)).ToHexString();
			this.b = GetRandomBytes(128).ToBigInteger();
			var gModb = BigInteger.ModPow(g, b, N);
			var k = H.ComputeHash(Array.Empty<byte>().Concat(N.ToArray()).Concat(g.ToArray()).ToArray()).ToBigInteger();
			this.B = BigInteger.Remainder((BigInteger.Add(BigInteger.Multiply(this.Account.PasswordVerifier.ToBigInteger(), k), gModb)), N);

			this.LogonChallenge = Array.Empty<byte>()
				.Concat(new byte[] { 0 })
				.Concat(this.IdentitySalt.ToByteArray())
				.Concat(this.Account.Salt)
				.Concat(B.ToArray(128))
				.Concat(b.ToArray(128))
				.ToArray();
		}

		public static byte[] CalculatePasswordVerifierForAccount(string email, string password, byte[] salt)
		{

			var identitySalt = H.ComputeHash(Encoding.ASCII.GetBytes(email)).ToHexString();
			var pBytes = H.ComputeHash(Encoding.ASCII.GetBytes(identitySalt.ToUpper() + ":" + password.ToUpper()));
			var x = H.ComputeHash(Array.Empty<byte>().Concat(salt).Concat(pBytes).ToArray()).ToBigInteger();

			return BigInteger.ModPow(g, x, N).ToArray(128);
		}

		public bool Verify(byte[] A_bytes, byte[] M_client, byte[] seed)
		{
			var A = A_bytes.ToBigInteger();
			var u = H.ComputeHash(Array.Empty<byte>().Concat(A_bytes).Concat(B.ToArray(128)).ToArray()).ToBigInteger();

			var S_s = BigInteger.ModPow(BigInteger.Multiply(A, BigInteger.ModPow(this.Account.PasswordVerifier.ToBigInteger(), u, N)), b, N);
			this.SessionKey = Calc_K(S_s.ToArray(128));
			byte[] K_s = this.SessionKey;

			var hashgxorhashN = Hash_g_and_N_and_xor_them().ToBigInteger();
			var hashedIdentitySalt = H.ComputeHash(Encoding.ASCII.GetBytes(this.IdentitySalt));

			var M = H.ComputeHash(Array.Empty<byte>()
				.Concat(hashgxorhashN.ToArray(32))
				.Concat(hashedIdentitySalt)
				.Concat(this.Account.Salt.ToArray())
				.Concat(A_bytes)
				.Concat(B.ToArray(128))
				.Concat(K_s)
				.ToArray());

			var M_server = H.ComputeHash(Array.Empty<byte>()
				.Concat(A_bytes)
				.Concat(M_client)
				.Concat(K_s)
				.ToArray());

			LogonProof = Array.Empty<byte>()
				.Concat(new byte[] { 3 })
				.Concat(M_server)
				.Concat(B.ToArray(128))
				.ToArray();

			if (M.CompareTo(M_client))
				return true;
			else
				return false;
		}

		public static byte[] GetRandomBytes(int count)
		{
			var rnd = new Random();
			var result = new byte[count];
			rnd.NextBytes(result);
			return result;
		}

		private byte[] Calc_K(byte[] S)
		{
			var K = new byte[64];

			var half_S = new byte[64];

			for (int i = 0; i < 64; ++i)
				half_S[i] = S[i * 2];

			var p1 = H.ComputeHash(half_S);

			for (int i = 0; i < 32; ++i)
				K[i * 2] = p1[i];

			for (int i = 0; i < 64; ++i)
				half_S[i] = S[i * 2 + 1];

			var p2 = H.ComputeHash(half_S);

			for (int i = 0; i < 32; ++i)
				K[i * 2 + 1] = p2[i];

			return K;
		}

		private byte[] Hash_g_and_N_and_xor_them()
		{
			var hash_N = H.ComputeHash(N.ToArray());
			var hash_g = H.ComputeHash(g.ToArray());

			for (var i = 0; i < 32; ++i)
				hash_N[i] ^= hash_g[i];

			return hash_N;
		}

		private static readonly BigInteger g = new byte[] { 0x02 }.ToBigInteger();

		private static readonly BigInteger N = new byte[]
		{
			0xAB, 0x24, 0x43, 0x63, 0xA9, 0xC2, 0xA6, 0xC3, 0x3B, 0x37, 0xE4, 0x61, 0x84, 0x25, 0x9F, 0x8B,
			0x3F, 0xCB, 0x8A, 0x85, 0x27, 0xFC, 0x3D, 0x87, 0xBE, 0xA0, 0x54, 0xD2, 0x38, 0x5D, 0x12, 0xB7,
			0x61, 0x44, 0x2E, 0x83, 0xFA, 0xC2, 0x21, 0xD9, 0x10, 0x9F, 0xC1, 0x9F, 0xEA, 0x50, 0xE3, 0x09,
			0xA6, 0xE5, 0x5E, 0x23, 0xA7, 0x77, 0xEB, 0x00, 0xC7, 0xBA, 0xBF, 0xF8, 0x55, 0x8A, 0x0E, 0x80,
			0x2B, 0x14, 0x1A, 0xA2, 0xD4, 0x43, 0xA9, 0xD4, 0xAF, 0xAD, 0xB5, 0xE1, 0xF5, 0xAC, 0xA6, 0x13,
			0x1C, 0x69, 0x78, 0x64, 0x0B, 0x7B, 0xAF, 0x9C, 0xC5, 0x50, 0x31, 0x8A, 0x23, 0x08, 0x01, 0xA1,
			0xF5, 0xFE, 0x31, 0x32, 0x7F, 0xE2, 0x05, 0x82, 0xD6, 0x0B, 0xED, 0x4D, 0x55, 0x32, 0x41, 0x94,
			0x29, 0x6F, 0x55, 0x7D, 0xE3, 0x0F, 0x77, 0x19, 0xE5, 0x6C, 0x30, 0xEB, 0xDE, 0xF6, 0xA7, 0x86
		}.ToBigInteger();
	}
}
