// Lab 4: one topic: its messages, in order, and who listens to it.
namespace BrokerCore;

public class Topic
{
    public string Name { get; }

    // Every message of the topic, in id order; this list is what goes into data/<name>.json.
    public List<Message> Messages { get; } = new List<Message>();

    public List<Subscriber> Subscribers { get; } = new List<Subscriber>();

    // Whoever reads or changes the two lists above holds this lock first.
    public object Lock { get; } = new object();

    public Topic(string name)
    {
        Name = name;
    }

    // Ids start at 1 and grow by one, so the last id is also the number of messages.
    public long LastId
    {
        get { return Messages.Count == 0 ? 0 : Messages[Messages.Count - 1].Id; }
    }
}
