// Lab 4, Part 1: the message broker over HTTP, on HttpListener.
using System.Net;
using System.Text;
using BrokerCore;
using HttpBroker;

int port = 8080;
if (args.Length > 1 || (args.Length == 1 && !int.TryParse(args[0], out port)))
{
    Console.WriteLine("Usage: HttpBroker [port]      (default 8080)");
    return;
}

Console.OutputEncoding = Encoding.UTF8;
try
{
    MessageBroker broker = new MessageBroker("data");
    Tokens tokens = Tokens.Load("tokens.json");
    HttpListener listener = StartListener(port);

    Log.Info($"messages in {broker.DataFolder}");
    Log.Info($"{tokens.Count} publishers and their tokens in {Path.GetFullPath("tokens.json")}");
    broker.Start();

    HttpApi api = new HttpApi(broker, tokens);
    while (true)
    {
        HttpListenerContext context = await listener.GetContextAsync();
        _ = Task.Run(() => api.HandleAsync(context));    // every request on its own task: many clients at once
    }
}
catch (Exception e)
{
    Console.WriteLine($"The broker cannot start: {e.Message}");
}

// "+" means every network card, so other computers can connect; Windows allows it only after allow_lan.ps1 (or as admin).
static HttpListener StartListener(int port)
{
    HttpListener listener = new HttpListener();
    listener.Prefixes.Add($"http://+:{port}/");
    try
    {
        listener.Start();
        Log.Info($"HTTP broker on port {port}, other computers can connect: http://<IP>:{port}");
        Log.Info($"this computer's IPs: {Addresses.List()}");
        return listener;
    }
    catch (HttpListenerException)
    {
        // Without that permission, only this computer can connect.
        listener = new HttpListener();
        listener.Prefixes.Add($"http://localhost:{port}/");
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        Log.Info($"HTTP broker on http://localhost:{port}/ only; run allow_lan.ps1 once, as admin, for other computers");
        return listener;
    }
}
