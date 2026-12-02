// Lab 4, Part 2: the message broker over gRPC, with no HTTP API.
using System.Text;
using BrokerCore;
using GrpcBroker;
using Microsoft.AspNetCore.Server.Kestrel.Core;

int port = 50051;
if (args.Length > 1 || (args.Length == 1 && !int.TryParse(args[0], out port)))
{
    Console.WriteLine("Usage: GrpcBroker [port]      (default 50051)");
    return;
}

Console.OutputEncoding = Encoding.UTF8;
try
{
    MessageBroker broker = new MessageBroker("data");
    Tokens tokens = Tokens.Load("tokens.json");

    WebApplicationBuilder builder = WebApplication.CreateBuilder();
    builder.Logging.SetMinimumLevel(LogLevel.Warning);    // our own log is enough

    // Every network card, plain HTTP/2 without TLS: gRPC needs HTTP/2.
    builder.WebHost.ConfigureKestrel(kestrel => kestrel.ListenAnyIP(port, listen => listen.Protocols = HttpProtocols.Http2));

    builder.Services.AddGrpc();
    builder.Services.AddSingleton(broker);    // one broker and one token list, given to BrokerService
    builder.Services.AddSingleton(tokens);

    WebApplication app = builder.Build();
    app.MapGrpcService<BrokerService>();      // the only thing it answers: the calls of broker.proto

    Log.Info($"messages in {broker.DataFolder}");
    Log.Info($"{tokens.Count} publishers and their tokens in {Path.GetFullPath("tokens.json")}");
    broker.Start();
    Log.Info($"gRPC broker on port {port}, other computers can connect: http://<IP>:{port}");
    Log.Info($"this computer's IPs: {Addresses.List()}");
    await app.RunAsync();
}
catch (Exception e)
{
    Console.WriteLine($"The broker cannot start: {e.Message}");
}
