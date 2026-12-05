using System.Formats.Asn1;
using System.Net;
using System.Net.Sockets;
using Directory.Core;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Directory.Module.Ldap;

internal sealed class LdapServer(IDirectoryIdentity identity, IConfiguration config, ILogger<LdapServer> log) : BackgroundService
{
    public const string EnabledKey = "Directory:Ldap:Enabled";
    public const string PortKey = "Directory:Ldap:Port";
    public const int DefaultPort = 10389;

    readonly SemaphoreSlim slots = new(LdapQuery.MaxConnections, LdapQuery.MaxConnections);

    public static bool Enabled(IConfiguration config) => bool.TryParse(config[EnabledKey], out var on) && on;

    public static int Port(IConfiguration config) => int.TryParse(config[PortKey], out var port) ? port : DefaultPort;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var listener = new TcpListener(IPAddress.Loopback, Port(config));
        listener.Start();
        log.LogInformation("Read-only LDAP listening on {Endpoint}", listener.LocalEndpoint);
        try
        {
            await Accept(listener, stoppingToken);
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            listener.Stop();
        }
    }

    async Task Accept(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            var client = await listener.AcceptTcpClientAsync(stop);
            _ = Task.Run(() => Serve(client, stop), stop);
        }
    }

    async Task Serve(TcpClient client, CancellationToken stop)
    {
        using (client)
        {
            if (await slots.WaitAsync(0, stop))
            {
                await Held(client, stop);
            }
        }
    }

    async Task Held(TcpClient client, CancellationToken stop)
    {
        try
        {
            await Session(client.GetStream(), stop);
        }
        catch (Exception e) when (Closed(e))
        {
            log.LogDebug(e, "LDAP connection closed");
        }
        finally
        {
            slots.Release();
        }
    }

    static bool Closed(Exception e) => e is IOException or SocketException or AsnContentException or OperationCanceledException or ArgumentException;

    async Task Session(NetworkStream stream, CancellationToken stop)
    {
        string? bound = null;
        for (var message = await LdapWire.ReadMessage(stream, stop); message is not null; message = await LdapWire.ReadMessage(stream, stop))
        {
            var request = LdapWire.Parse(message);
            if (request is UnbindRequest)
            {
                return;
            }

            bound = await Answer(stream, request, bound, stop);
        }
    }

    Task<string?> Answer(Stream stream, LdapRequest request, string? bound, CancellationToken stop) => request switch
    {
        BindRequest bind => Bind(stream, bind, stop),
        SearchRequest search when bound is not null => Search(stream, search, bound, stop),
        SearchRequest search => Send(stream, LdapWire.Result(search.Id, LdapWire.DoneOp, LdapCodes.OperationsError, "Bind with an account and password first."), bound, stop),
        RefusedSearch refused => Send(stream, LdapWire.Result(refused.Id, LdapWire.DoneOp, refused.Code, refused.Message), bound, stop),
        OtherRequest { Operation: LdapWire.AbandonOp } => Task.FromResult(bound),
        _ => Send(stream, LdapWire.Result(request.Id, Reply(request), LdapCodes.UnwillingToPerform, "This directory is read only over LDAP."), bound, stop),
    };

    static int Reply(LdapRequest request) =>
        request is OtherRequest { Operation: LdapWire.ExtendedOp } ? LdapWire.ExtendedResponseOp : ((OtherRequest)request).Operation + 1;

    async Task<string?> Bind(Stream stream, BindRequest bind, CancellationToken stop)
    {
        var account = LdapQuery.AccountOf(bind.Name);
        var ok = bind is { Version: 3, Password.Length: > 0 } && account.Length > 0 && await identity.SignIn(account, bind.Password, stop);
        var code = ok ? LdapCodes.Success : LdapCodes.InvalidCredentials;
        return await Send(stream, LdapWire.Result(bind.Id, LdapWire.BindResponseOp, code, ok ? "" : "Bind failed."), ok ? account : null, stop);
    }

    async Task<string?> Search(Stream stream, SearchRequest request, string bound, CancellationToken stop)
    {
        using var timer = CancellationTokenSource.CreateLinkedTokenSource(stop);
        timer.CancelAfter(LdapQuery.MaxSearchTime);
        try
        {
            var found = LdapQuery.Run(await identity.Entries(timer.Token), request.Search);
            foreach (var entry in found.Entries)
            {
                await stream.WriteAsync(LdapWire.Entry(request.Id, entry), timer.Token);
            }

            return await Send(stream, LdapWire.Result(request.Id, LdapWire.DoneOp, found.Code, found.Message), bound, stop);
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested)
        {
            return await Send(stream, LdapWire.Result(request.Id, LdapWire.DoneOp, LdapCodes.TimeLimitExceeded, "The search took longer than 5 seconds."), bound, stop);
        }
    }

    static async Task<string?> Send(Stream stream, byte[] message, string? bound, CancellationToken stop)
    {
        await stream.WriteAsync(message, stop);
        return bound;
    }
}
