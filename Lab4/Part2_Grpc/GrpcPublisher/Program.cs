// Lab 4, Part 2: publishes every line the user types to one topic, over gRPC.
using System.Text;
using Contract;
using Grpc.Core;
using Grpc.Net.Client;

if (args.Length != 3)
{
    Console.WriteLine("Usage: GrpcPublisher <broker address> <topic> <your name>");
    Console.WriteLine("  e.g. GrpcPublisher http://localhost:50051 grades teacher");
    return;
}
string address = args[0];
string topic = args[1];
string name = args[2];

Console.OutputEncoding = Encoding.UTF8;

// Lecture 8: a token is never written in the code; it comes from the keyboard.
Console.Write("Token (Enter for none): ");
string token = (Console.ReadLine() ?? "").Trim();

// The metadata of every call: in gRPC it takes the place of the HTTP headers.
Metadata headers = new Metadata();
if (token != "")
    headers.Add("authorization", "Bearer " + token);

// One channel (one HTTP/2 connection) for the whole program; the client is generated from broker.proto.
using GrpcChannel channel = GrpcChannel.ForAddress(address);
Broker.BrokerClient broker = new Broker.BrokerClient(channel);
TimeSpan timeLimit = TimeSpan.FromSeconds(10);

Console.WriteLine($"Publishing to [{topic}] as {name}. Type a message and press Enter (Ctrl+C to stop).");

string line;
while ((line = Console.ReadLine()) != null)
{
    if (line.Trim() == "")
        continue;

    PublishRequest request = new PublishRequest { Topic = topic, Sender = name, Body = line };
    try
    {
        // Looks like a method call; the deadline is the time limit of the call.
        PublishReply reply = await broker.PublishAsync(request, headers, DateTime.UtcNow.Add(timeLimit));
        Console.WriteLine($"  #{reply.Id} accepted");
    }
    catch (RpcException e)
    {
        // Unauthenticated, PermissionDenied, InvalidArgument, Unavailable (no broker), DeadlineExceeded, ...
        // No automatic retry: the message could be published twice.
        Console.WriteLine($"  {e.StatusCode}: {e.Status.Detail}");
    }
}
