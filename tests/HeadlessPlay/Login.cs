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
