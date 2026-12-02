// Lab 4, Part 2: shows the messages of one topic as they arrive, over a gRPC stream; without a topic, lists the topics.
using System.Text;
using Contract;
using Grpc.Core;
using Grpc.Net.Client;

if (args.Length < 1 || args.Length > 2)
{
    Console.WriteLine("Usage: GrpcSubscriber <broker address> [topic]");
    Console.WriteLine("  e.g. GrpcSubscriber http://localhost:50051 grades     (without a topic: the list of topics)");
    return;
}
string address = args[0];

Console.OutputEncoding = Encoding.UTF8;

using GrpcChannel channel = GrpcChannel.ForAddress(address);
Broker.BrokerClient broker = new Broker.BrokerClient(channel);

if (args.Length == 1)
{
    await ShowTopics(broker);
    return;
}
string topic = args[1];

TimeSpan retryDelay = TimeSpan.FromSeconds(2);
long? lastId = null;    // the last message we know of; after a reconnect we ask for the ones after it

while (true)
{
    try
    {
        SubscribeRequest request = new SubscribeRequest { Topic = topic };
        if (lastId != null)
            request.After = lastId.Value;

        // Server streaming: one request, then the messages come for as long as the stream is open.
        using AsyncServerStreamingCall<Message> call = broker.Subscribe(request);

        Metadata headers = await call.ResponseHeadersAsync;
        string lastIdText = headers.GetValue("last-id");
        if (lastId == null && lastIdText != null)
            lastId = long.Parse(lastIdText);

        Console.WriteLine($"Subscribed to [{topic}] at {address}. Waiting for messages (Ctrl+C to stop).");

        await foreach (Message message in call.ResponseStream.ReadAllAsync())
        {
            Console.WriteLine($"[{message.Topic}] {message.Sender}: {message.Body}   (#{message.Id}, {message.Time.ToDateTime().ToLocalTime():HH:mm:ss})");
            lastId = message.Id;
        }
        Console.WriteLine("The broker closed the stream.");
    }
    catch (RpcException e) when (e.StatusCode == StatusCode.InvalidArgument)
    {
        Console.WriteLine($"{e.StatusCode}: {e.Status.Detail}");
        return;    // our mistake: asking again will not help
    }
    catch (RpcException e)
    {
        Console.WriteLine($"Lost the broker: {e.StatusCode}");
    }

    // Subscribing only reads, so asking again is safe.
    Console.WriteLine($"Trying again in {retryDelay.TotalSeconds} s...");
    await Task.Delay(retryDelay);
}

// ListTopics: every topic, its size and its subscribers.
static async Task ShowTopics(Broker.BrokerClient broker)
{
    try
    {
        ListTopicsReply reply = await broker.ListTopicsAsync(new ListTopicsRequest(), deadline: DateTime.UtcNow.AddSeconds(10));
        Console.WriteLine($"{reply.Topics.Count} topics");
        foreach (TopicInfo topic in reply.Topics)
            Console.WriteLine($"  {topic.Topic,-15} {topic.Size,6} messages {topic.Subscribers,4} subscribers");
    }
    catch (RpcException e)
    {
        Console.WriteLine($"Broker unreachable: {e.StatusCode} {e.Status.Detail}");
    }
}
