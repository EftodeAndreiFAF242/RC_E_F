// Lab 4, Part 2: the three calls of broker.proto, on top of the same broker as Part 1.
using BrokerCore;
using Google.Protobuf.WellKnownTypes;
using Grpc.Core;

namespace GrpcBroker;

// Contract.X = a class generated from broker.proto; Message, Subscriber, ... without "Contract." = BrokerCore.
public class BrokerService : Contract.Broker.BrokerBase
{
    private readonly MessageBroker _broker;
    private readonly Tokens _tokens;

    // ASP.NET Core passes the broker and the tokens registered with AddSingleton in Program.cs.
    public BrokerService(MessageBroker broker, Tokens tokens)
    {
        _broker = broker;
        _tokens = tokens;
    }

    // One request, one answer: queues the message and answers at once with its id.
    public override Task<Contract.PublishReply> Publish(Contract.PublishRequest request, ServerCallContext context)
    {
        string client = ClientOf(context);
        const string what = "Publish";
        string topic = request.Topic;

        // Task 3: the token comes in the metadata (the headers of gRPC): authorization: Bearer <token>.
        string authorization = context.RequestHeaders.GetValue("authorization");
        Publisher publisher = _tokens.Find(authorization);
        if (publisher == null)
        {
            string why = authorization == null ? "no token" : "unknown token";
            throw Fail(StatusCode.Unauthenticated, why + "; send the metadata authorization: Bearer <token>", client, what, topic);
        }
        if (!MessageBroker.IsValidTopic(topic))
            throw Fail(StatusCode.InvalidArgument, "a topic name has 1-40 characters: a-z, 0-9, - and _", client, what, topic);
        if (!publisher.MayPublishTo(topic))
            throw Fail(StatusCode.PermissionDenied, $"{publisher.Name} may not publish to {topic}", client, what, topic);

        string problem = MessageBroker.CheckMessage(request.Sender, request.Body);
        if (problem != null)
            throw Fail(StatusCode.InvalidArgument, problem, client, what, topic);

        Message message;
        try
        {
            message = _broker.Publish(topic, request.Sender, request.Body);
        }
        catch (Exception e)
        {
            throw Fail(StatusCode.Internal, $"{e.GetType().Name}: {e.Message}", client, what, topic);    // e.g. the disk is full
        }

        Log.Write(client, what, topic, message.Id, $"OK (token of {publisher.Name})");
        Contract.PublishReply reply = new Contract.PublishReply { Id = message.Id, Time = Timestamp.FromDateTime(message.Time) };
        return Task.FromResult(reply);
    }

    // One request, a stream of answers: stays open, and every new message of the topic goes into it.
    public override async Task Subscribe(Contract.SubscribeRequest request, IServerStreamWriter<Contract.Message> responseStream, ServerCallContext context)
    {
        string client = ClientOf(context);
        const string what = "Subscribe";
        string topic = request.Topic;

        if (!MessageBroker.IsValidTopic(topic))
            throw Fail(StatusCode.InvalidArgument, "a topic name has 1-40 characters: a-z, 0-9, - and _", client, what, topic);

        long? after = request.HasAfter ? request.After : null;
        Subscriber subscriber = _broker.Subscribe(topic, after, client);
        long current = 0;
        try
        {
            // The answer's metadata, sent now: the last id when it subscribed (like X-Last-Id in Part 1).
            await context.WriteResponseHeadersAsync(new Metadata { { "last-id", subscriber.StartAfter.ToString() } });
            Log.Write(client, what, topic, 0, after == null ? "OK, subscribed" : $"OK, subscribed, after #{after}");

            // The mailbox gets messages from the delivery task; this loop writes them into the stream.
            // context.CancellationToken fires when the subscriber goes away.
            await foreach (Message message in subscriber.Mailbox.Reader.ReadAllAsync(context.CancellationToken))
            {
                current = message.Id;
                await responseStream.WriteAsync(ToContract(message));
                Log.Write(client, "deliver", topic, message.Id, "ok");
                current = 0;
            }
        }
        catch (Exception e) when (e is OperationCanceledException || e is IOException || e is InvalidOperationException)
        {
            // The stream is closed: the subscriber is gone. The others are not affected.
            Log.Write(client, "deliver", topic, current, "stopped: subscriber gone, forgotten");
        }
        finally
        {
            _broker.Unsubscribe(subscriber);
        }
    }

    // The topics, their sizes and their subscribers.
    public override Task<Contract.ListTopicsReply> ListTopics(Contract.ListTopicsRequest request, ServerCallContext context)
    {
        Contract.ListTopicsReply reply = new Contract.ListTopicsReply();
        foreach (TopicInfo topic in _broker.ListTopics())
            reply.Topics.Add(new Contract.TopicInfo { Topic = topic.Name, Size = topic.Size, Subscribers = topic.Subscribers });

        Log.Write(ClientOf(context), "ListTopics", null, 0, $"OK, {reply.Topics.Count} topics");
        return Task.FromResult(reply);
    }

    // Our message -> the message of the contract.
    private static Contract.Message ToContract(Message message)
    {
        return new Contract.Message
        {
            Id = message.Id,
            Topic = message.Topic,
            Sender = message.Sender,
            Body = message.Body,
            Time = Timestamp.FromDateTime(message.Time)
        };
    }

    // "ipv4:192.168.1.7:51234" -> "192.168.1.7:51234"
    private static string ClientOf(ServerCallContext context)
    {
        return context.Peer.Substring(context.Peer.IndexOf(':') + 1);
    }

    // Logs a call the broker cannot accept; the RpcException carries the status code to the client.
    private static RpcException Fail(StatusCode code, string error, string client, string what, string topic)
    {
        Log.Write(client, what, topic, 0, $"{code}: {error}");
        return new RpcException(new Status(code, error));
    }
}
