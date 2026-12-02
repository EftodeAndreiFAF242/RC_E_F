// Lab 4: the broker itself, the same for HTTP (Part 1) and gRPC (Part 2).
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Threading.Channels;
using Newtonsoft.Json;

namespace BrokerCore;

public class MessageBroker
{
    public const int MaxSenderLength = 40;
    public const int MaxBodyLength = 10_000;

    // A topic name is also a file name (data/<name>.json), so only these characters, at most 40.
    private static readonly Regex TopicName = new Regex("^[a-z0-9_-]{1,40}$");

    // Thread-safe dictionary: many requests look up and add topics at the same time (Module 3).
    private readonly ConcurrentDictionary<string, Topic> _topics = new ConcurrentDictionary<string, Topic>();

    // The queue: the requests are the producers, the delivery task is the consumer.
    private readonly Channel<Message> _queue = Channel.CreateUnbounded<Message>();

    private readonly Storage _storage;

    // Loads every topic saved on disk before the restart (Task 2).
    public MessageBroker(string dataFolder)
    {
        _storage = new Storage(dataFolder);
        foreach (Topic topic in _storage.LoadAll())
            _topics[topic.Name] = topic;
    }

    public string DataFolder
    {
        get { return _storage.Folder; }
    }

    // Starts the delivery task, in the background.
    public void Start()
    {
        Task.Run(DeliverAsync);
    }

    public static bool IsValidTopic(string name)
    {
        return name != null && TopicName.IsMatch(name);
    }

    // What is wrong with a message, or null when it is fine.
    public static string CheckMessage(string sender, string body)
    {
        if (string.IsNullOrWhiteSpace(sender) || string.IsNullOrWhiteSpace(body))
            return "a message needs a sender and a body";
        if (sender.Length > MaxSenderLength)
            return $"the sender has at most {MaxSenderLength} characters";
        if (body.Length > MaxBodyLength)
            return $"the body has at most {MaxBodyLength} characters";
        return null;
    }

    // Gives the message its id and time, saves it, queues it, and returns at once: no waiting for subscribers.
    public Message Publish(string topicName, string sender, string body)
    {
        Topic topic = _topics.GetOrAdd(topicName, name => new Topic(name));

        // One publish at a time per topic: two publishers never get the same id.
        lock (topic.Lock)
        {
            Message message = new Message
            {
                Id = topic.LastId + 1,
                Topic = topicName,
                Sender = sender,
                Body = body,
                Time = DateTime.UtcNow
            };

            topic.Messages.Add(message);
            try
            {
                _storage.Save(topic);    // on disk before we answer "accepted"
            }
            catch
            {
                topic.Messages.RemoveAt(topic.Messages.Count - 1);    // not saved, so not accepted
                throw;
            }

            // Still inside the lock, so the queue gets the messages of a topic in id order.
            _queue.Writer.TryWrite(message);
            return message;
        }
    }

    // Registers a subscriber; with "after", it first gets the messages it missed (after a restart).
    public Subscriber Subscribe(string topicName, long? after, string client)
    {
        Topic topic = _topics.GetOrAdd(topicName, name => new Topic(name));
        Subscriber subscriber = new Subscriber(client, topicName);

        // Under the same lock as Publish: no message can slip in between the old ones and the new ones.
        lock (topic.Lock)
        {
            long from = after ?? topic.LastId;    // no "after": only new messages
            foreach (Message message in topic.Messages)
            {
                if (message.Id > from)
                    subscriber.Mailbox.Writer.TryWrite(message);
            }

            subscriber.StartAfter = topic.LastId;
            topic.Subscribers.Add(subscriber);
        }
        return subscriber;
    }

    // Forgets a subscriber that is gone.
    public void Unsubscribe(Subscriber subscriber)
    {
        Topic topic = _topics[subscriber.Topic];
        lock (topic.Lock)
        {
            topic.Subscribers.Remove(subscriber);
        }
        subscriber.Mailbox.Writer.TryComplete();
    }

    // The topics, their sizes and how many subscribers each has, sorted by name.
    public List<TopicInfo> ListTopics()
    {
        List<TopicInfo> list = new List<TopicInfo>();
        foreach (Topic topic in _topics.Values)
        {
            lock (topic.Lock)
            {
                list.Add(new TopicInfo { Name = topic.Name, Size = topic.Messages.Count, Subscribers = topic.Subscribers.Count });
            }
        }
        list.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return list;
    }

    // The delivery task: takes the messages out of the queue, in order, and puts each one in the mailbox of every subscriber of its topic.
    private async Task DeliverAsync()
    {
        // await foreach waits for the next message without holding a thread.
        await foreach (Message message in _queue.Reader.ReadAllAsync())
        {
            Topic topic = _topics[message.Topic];
            lock (topic.Lock)
            {
                foreach (Subscriber subscriber in topic.Subscribers)
                {
                    if (message.Id > subscriber.StartAfter)
                        subscriber.Mailbox.Writer.TryWrite(message);    // never waits: a slow subscriber cannot stop the others
                }
            }
        }
    }
}

// One line of the GET /topics answer.
public class TopicInfo
{
    [JsonProperty("topic")]
    public string Name { get; set; }

    [JsonProperty("size")]
    public long Size { get; set; }

    [JsonProperty("subscribers")]
    public int Subscribers { get; set; }
}
