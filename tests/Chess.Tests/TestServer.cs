extern alias server;

using Chess.Sdk;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Chess.Tests;

/// <summary>Настоящий сервер на свободном порту. Данные — во временной папке, её можно передать следующему серверу.</summary>
public sealed class TestServer : WebApplicationFactory<server::Program>
{
    private readonly TimeProvider time;

    public TestServer(string? data = null, int port = 0, TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        Data = data ?? Directory.CreateTempSubdirectory("chess-arena-").FullName;
        UseKestrel(port);
        StartServer();
    }

    public string Data { get; }

    public string Url => ClientOptions.BaseAddress.ToString();

    public async Task<IChessClient> RegisterAsync(string name)
    {
        var session = await new ChessHttpClient(Url).RegisterAsync(name);
        return new ChessHttpClient(Url, session.Token);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Data", Data);
        builder.ConfigureTestServices(services => services.AddSingleton(time));
    }
}
