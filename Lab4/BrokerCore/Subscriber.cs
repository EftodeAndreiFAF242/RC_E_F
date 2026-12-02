// Lab 4: one subscriber (an open HTTP answer or a gRPC stream) and its mailbox.
using System.Threading.Channels;

namespace BrokerCore;

public class Subscriber
{
    // Who it is in the log: "192.168.1.7:51234".
    public string Client { get; }

    public string Topic { get; }

    // Messages up to this id were already put in the mailbox by Subscribe, so the delivery skips them.
    public long StartAfter { get; set; }

    // The mailbox: the delivery task drops messages in, the subscriber's connection sends them out, in order.
    public Channel<Message> Mailbox { get; } = Channel.CreateUnbounded<Message>();

    public Subscriber(string client, string topic)
    {
        Client = client;
        Topic = topic;
    }
}
