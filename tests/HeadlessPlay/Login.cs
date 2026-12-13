using System.Net;
using System.Net.Sockets;
using System.Text;
using DiIiS_NA.LoginServer.AccountsSystem;
using DiIiS_NA.REST;
using DiIiS_NA.REST.Manager;

namespace HeadlessPlay;

/// <summary>
/// Posts to the REST login endpoint the client's battle.net login page uses, on a private port:
/// addresses typed in another case (#39) and malformed login bodies (#25).
/// </summary>
internal static class Login
{
    const string Password = "Headless1";

    public static bool Run(Options o)
    {
        var port = o.Port + 2;
        var rest = new SocketManager<RestSession>();
        // Production never stops this listener, and closing it throws from its accept loop, so it stays
        // open until the harness exits.
        if (!Scenarios.Expect(rest.StartNetwork("127.0.0.1", port), $"the REST listener starts on port {port}")) return false;
        var tag = Guid.NewGuid().ToString("N")[..8];
        var email = $"Case.{tag}@Headless";
        var created = AccountManager.CreateAccount(email, Password, "Case" + tag[..4]);
        if (!Scenarios.Expect(created != null, $"account {email} is created")) return false;

        var ok = Scenarios.Expect(LogsIn(port, email), $"{email} logs in as typed at creation");
        ok &= Scenarios.Expect(LogsIn(port, email.ToLowerInvariant()), $"{email.ToLowerInvariant()} logs in");
        // After a restart the account is only in the database.
        AccountManager.LoadedAccounts.TryRemove(created.PersistentID, out _);
        var found = AccountManager.GetAccountByEmail(email.ToUpperInvariant());
        ok &= Scenarios.Expect(found?.PersistentID == created.PersistentID,
            $"an account that is not loaded is found by {email.ToUpperInvariant()} (got {found?.Email ?? "nothing"})");

        // Edge cases on AccountManager lookups: missing, empty/null, and duplicate loaded accounts must not throw.
        ok &= Scenarios.Expect(AccountManager.GetAccountByEmail(null) == null, "GetAccountByEmail(null) returns null");
        ok &= Scenarios.Expect(AccountManager.GetAccountByEmail("") == null, "GetAccountByEmail(\"\") returns null");
        ok &= Scenarios.Expect(AccountManager.GetAccountByEmail($"missing.{tag}@headless") == null, "GetAccountByEmail(missing) returns null");
        ok &= Scenarios.Expect(AccountManager.GetAccountBySaltTicket(null) == null, "GetAccountBySaltTicket(null) returns null");
        ok &= Scenarios.Expect(AccountManager.GetAccountBySaltTicket("nonexistent ticket") == null, "GetAccountBySaltTicket(missing) returns null");

        const ulong fakeDuplicateId = 999_999_999;
        AccountManager.LoadedAccounts.TryAdd(fakeDuplicateId, new DiIiS_NA.LoginServer.AccountsSystem.Account(created.DBAccount));
        try
        {
            var dupFound = AccountManager.GetAccountByEmail(email);
            ok &= Scenarios.Expect(dupFound != null, "GetAccountByEmail returns a match instead of throwing on duplicate loaded entries");
        }
        finally
        {
            AccountManager.LoadedAccounts.TryRemove(fakeDuplicateId, out _);
        }

        ok &= Scenarios.Expect(Post(port, null).StartsWith("HTTP/1.1 400"), "a login post without a body is refused with 400");
        ok &= Scenarios.Expect(Post(port, "{\"inputs\":").StartsWith("HTTP/1.1 400"), "a login post with a truncated body is refused with 400");
        ok &= Scenarios.Expect(Post(port, "{\"inputs\":[{\"input_id\":\"account_name\",\"value\":null},{\"input_id\":\"password\",\"value\":null}]}").StartsWith("HTTP/1.1 400"),
            "a login post with null input values is refused with 400");
        ok &= Scenarios.Expect(LogsIn(port, email.ToLowerInvariant()), "the listener still accepts a valid login afterwards");
        ok &= LegacyAccounts(port, tag);
        ok &= RpcDispatch(created);
        return ok;
    }

    /// <summary>
    /// Accounts made before addresses were stored in lower case keep the address as typed in their row and salted
    /// ticket, and such data can hold the same address twice in two cases. No lookup may throw on them.
    /// </summary>
    static bool LegacyAccounts(int port, string tag)
    {
        var ok = true;
        DiIiS_NA.LoginServer.AccountsSystem.Account Legacy(string address)
        {
            var account = AccountManager.CreateAccount($"legacy.{Guid.NewGuid():N}@headless", Password, "Leg" + tag[..4]);
            account.DBAccount.Email = address;
            account.DBAccount.SaltedTicket = Password + " asa " + address;
            DiIiS_NA.Core.Storage.DBSessions.SessionUpdate(account.DBAccount);
            AccountManager.LoadedAccounts.TryRemove(account.PersistentID, out _);
            return account;
        }

        var mixed = $"Mixed.{tag}@Headless";
        var legacy = Legacy(mixed);
        ok &= Scenarios.Expect(LogsIn(port, mixed.ToLowerInvariant()), $"an account stored as {mixed} logs in as {mixed.ToLowerInvariant()}");
        ok &= Scenarios.Expect(AccountManager.GetAccountBySaltTicket(Password.ToUpperInvariant() + " asa " + mixed.ToLowerInvariant()) == null,
            "the password part of a login still has to match in case");
        ok &= Scenarios.Expect(AccountManager.GetAccountByEmail(mixed.ToUpperInvariant())?.PersistentID == legacy.PersistentID,
            $"it is found by {mixed.ToUpperInvariant()}");

        // The same address twice, in two cases, with one password: lookups pick one or refuse, never throw.
        var twice = $"Twice.{tag}@Headless";
        var first = Legacy(twice);
        var second = Legacy(twice.ToUpperInvariant());
        DiIiS_NA.LoginServer.AccountsSystem.Account byEmail = null, byTicket = null;
        Exception thrown = null;
        try
        {
            byEmail = AccountManager.GetAccountByEmail(twice.ToLowerInvariant());
            // Both loaded now, as after a login of each: the loaded-account scan sees two matches too.
            AccountManager.GetAccountByPersistentID(first.PersistentID);
            AccountManager.GetAccountByPersistentID(second.PersistentID);
            byEmail = AccountManager.GetAccountByEmail(twice) ?? byEmail;
            byTicket = AccountManager.GetAccountBySaltTicket(Password + " asa " + twice.ToLowerInvariant());
        }
        catch (Exception e) { thrown = e; }
        ok &= Scenarios.Expect(thrown == null, $"lookups on an address stored twice do not throw ({thrown?.GetType().Name}: {thrown?.Message})");
        ok &= Scenarios.Expect(byEmail != null && (byEmail.PersistentID == first.PersistentID || byEmail.PersistentID == second.PersistentID),
            "the address lookup returns one of the two accounts");
        ok &= Scenarios.Expect(byTicket == null, "a login shared by two accounts is refused instead of picking one");
        ok &= Scenarios.Expect(!LogsIn(port, twice.ToLowerInvariant()), "the REST login of that address is refused");
        ok &= Scenarios.Expect(LogsIn(port, mixed.ToLowerInvariant()), "the listener still accepts a valid login afterwards");
        return ok;
    }

    /// <summary>
    /// A battle.net call the server cannot handle (an unknown method, a handler that throws) is logged and dropped:
    /// nothing escapes the channel handler.
    /// </summary>
    static bool RpcDispatch(DiIiS_NA.LoginServer.AccountsSystem.Account account)
    {
        var ok = true;
        var client = new OfflineBattleClient.RecordingBattleClient(
            System.Reflection.DispatchProxy.Create<DotNetty.Transport.Channels.Sockets.ISocketChannel, OfflineBattleClient.NullChannel>());
        var read = typeof(DiIiS_NA.LoginServer.Battle.BattleClient).GetMethod("ChannelRead0",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var service = DiIiS_NA.LoginServer.ServicesSystem.Service.GetByID(0x1); // AuthenticationServer
        var verify = service.DescriptorForType.Methods.First(m => m.Name == "VerifyWebCredentials");
        Exception Call(uint methodId, Google.ProtocolBuffers.IMessage request, DotNetty.Transport.Channels.IChannelHandlerContext ctx)
        {
            var header = bgs.protocol.Header.CreateBuilder().SetServiceId(0).SetServiceHash(233634817).SetMethodId(methodId)
                .SetToken(1).SetSize((uint)request.SerializedSize).Build();
            try { read.Invoke(client, new object[] { ctx, new DiIiS_NA.LoginServer.Base.BNetPacket(header, request.ToByteArray()) }); }
            catch (System.Reflection.TargetInvocationException e) { return e.InnerException; }
            return null;
        }
        var stale = bgs.protocol.authentication.v1.VerifyWebCredentialsRequest.CreateBuilder()
            .SetWebCredentials(Google.ProtocolBuffers.ByteString.CopyFromUtf8("stale asa nobody@headless")).Build();
        var context = System.Reflection.DispatchProxy.Create<DotNetty.Transport.Channels.IChannelHandlerContext, OfflineBattleClient.NullContext>();

        var e1 = Call(999, stale, context);
        ok &= Scenarios.Expect(e1 == null, $"an unknown method id is dropped ({e1?.GetType().Name})");
        var e2 = Call(DiIiS_NA.LoginServer.Battle.BattleClient.GetMethodId(verify), stale, context);
        ok &= Scenarios.Expect(e2 == null && client.Account == null && client.LogonResults.Contains(2u),
            $"a logon with a stale ticket is refused with error 2 (results [{string.Join(",", client.LogonResults)}], {e2?.GetType().Name})");
        // No channel context: answering the call throws inside the handler.
        var e3 = Call(DiIiS_NA.LoginServer.Battle.BattleClient.GetMethodId(verify), stale, null);
        ok &= Scenarios.Expect(e3 == null, $"a handler that throws is caught by the dispatcher ({e3?.GetType().Name})");
        return ok;
    }

    static bool LogsIn(int port, string accountName)
    {
        var body = "{\"inputs\":[{\"input_id\":\"account_name\",\"value\":\"" + accountName +
                   "\"},{\"input_id\":\"password\",\"value\":\"" + Password + "\"}]}";
        var response = Post(port, body);
        Log.Info($"   login {accountName}: {response.Split('\n')[0].TrimEnd()}");
        return response.StartsWith("HTTP/1.1 200") && response.Contains("\"DONE\"");
    }

    static string Post(int port, string body)
    {
        using var client = new TcpClient();
        client.Connect(IPAddress.Loopback, port);
        client.ReceiveTimeout = 5000;
        var stream = client.GetStream();
        var request = "POST /battlenet/login HTTP/1.1\r\nHost: 127.0.0.1\r\nContent-Type: application/json\r\n" +
                      (body == null ? "\r\n" : $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n\r\n{body}");
        var bytes = Encoding.UTF8.GetBytes(request);
        stream.Write(bytes, 0, bytes.Length);
        var response = new StringBuilder();
        var buffer = new byte[4096];
        try
        {
            int n;
            while ((n = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                response.Append(Encoding.UTF8.GetString(buffer, 0, n));
                var text = response.ToString();
                if (text.Contains("\r\n\r\n") && text.TrimEnd().EndsWith("}")) break;
            }
        }
        catch (IOException) { }
        return response.ToString();
    }
}
