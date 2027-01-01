using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text.Json;
using HotspotManager.Services;

internal static class RestartChecks
{
    internal static async Task Run(UnicastIPAddressInformation loopback)
    {
        using var reservation = new TcpListener(IPAddress.Loopback, 0);
        reservation.Start();
        var port = ((IPEndPoint)reservation.LocalEndpoint).Port;
        reservation.Stop();
        var jar = new CookieContainer();
        var password = Guid.NewGuid().ToString();
        var credential = LanDashboard.CreateCredential(password);
        string persisted = JsonSerializer.Serialize(new SessionOptions(4,2));
        var login = new { username="admin",password,browser=true,remember=true };
        for (int start=0;start<2;start++)
        {
            var options = JsonSerializer.Deserialize<SessionOptions>(persisted);
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var host = new LanDashboard(loopback, port, credential, async (_, validate) =>
            {
                validate();
                entered.SetResult();
                await release.Task;
                return new { };
            }, sessionOptions: options);
            await host.StartAsync();
            // Exercise failed startup and disposal without disturbing the live listener.
            await using (var duplicate = new LanDashboard(loopback,port,credential,
                (_,_)=>throw new Exception("Unexpected request to duplicate listener")))
            {
                try
                {
                    await duplicate.StartAsync();
                    throw new Exception("Duplicate HTTPS bind succeeded");
                }
                catch (System.IO.IOException ex) when (ex.GetBaseException() is SocketException
                    { SocketErrorCode: SocketError.AddressAlreadyInUse or SocketError.AccessDenied }) { }
            }
            HttpClient OpenTab()
            {
                var handler = new HttpClientHandler
                {
                    UseProxy=false, CookieContainer=jar,
                    ServerCertificateCustomValidationCallback=(_,cert,_,_)=>cert!=null &&
                        host.Info.EndsWith(cert.GetCertHashString(System.Security.Cryptography.HashAlgorithmName.SHA256),StringComparison.Ordinal)
                };
                var client = new HttpClient(handler){BaseAddress=host.Url};
                client.DefaultRequestHeaders.Add("Origin",host.Url.GetLeftPart(UriPartial.Authority));
                return client;
            }
            using var tab = OpenTab();
            if (start==1 && (await tab.PostAsJsonAsync("/resume",new {})).StatusCode!=HttpStatusCode.Unauthorized)
                throw new Exception("Remembered session outlived the server");
            var signedIn = await tab.PostAsJsonAsync("/login",login);
            signedIn.EnsureSuccessStatusCode();
            var id = (await signedIn.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetGuid();
            tab.Dispose();
            using var reopened = OpenTab();
            var response = await reopened.PostAsJsonAsync("/resume",new {});
            response.EnsureSuccessStatusCode();
            if ((await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("sessionId").GetGuid()!=id)
                throw new Exception("Tab did not resume the current session");
            reopened.DefaultRequestHeaders.Add("X-RoutePilot-Session",id.ToString());
            var settings = await reopened.PostAsJsonAsync("/session-options",new {});
            settings.EnsureSuccessStatusCode();
            if (await settings.Content.ReadFromJsonAsync<SessionOptions>() != new SessionOptions(4,2))
                throw new Exception("Session policy reload");
            var request = reopened.PostAsJsonAsync("/api", new { action = "state" });
            var deadline = TimeSpan.FromSeconds(8);
            await entered.Task.WaitAsync(deadline);
            var stop = host.DisposeAsync().AsTask();
            try
            {
                if (stop.IsCompleted || !ReferenceEquals(stop, host.DisposeAsync().AsTask()))
                    throw new Exception("Concurrent dashboard shutdown did not wait on the same in-flight request");
            }
            finally { release.TrySetResult(); }
            using var retired = await request.WaitAsync(deadline);
            if (retired.StatusCode != HttpStatusCode.Unauthorized)
                throw new Exception("The retired dashboard returned an authorized in-flight response");
            await stop.WaitAsync(deadline);
        }
        Console.WriteLine("HTTPS restart, duplicate bind, in-flight shutdown and shared disposal passed");
    }
}
