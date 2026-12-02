// Lab 4, Part 1: the three requests of Table 2, and the answer to each.
using System.Net;
using System.Text;
using BrokerCore;
using Newtonsoft.Json;

namespace HttpBroker;

//   POST /topics/{topic}/messages     queues a message                 202 Accepted
//   GET  /topics/{topic}/stream       new messages, as they arrive     200 OK, an answer that stays open
//   GET  /topics                      the topics, and their sizes      200 OK
public class HttpApi
{
    private const int MaxRequestBytes = 64 * 1024;

    private readonly MessageBroker _broker;
    private readonly Tokens _tokens;

    public HttpApi(MessageBroker broker, Tokens tokens)
    {
        _broker = broker;
        _tokens = tokens;
    }

    // Answers one request; nothing a client sends can stop the broker.
    public async Task HandleAsync(HttpListenerContext context)
    {
        HttpListenerRequest request = context.Request;
        HttpListenerResponse response = context.Response;
        string client = request.RemoteEndPoint.ToString();
        string what = request.HttpMethod + " " + request.Url.AbsolutePath;

        try
        {
            // "/topics/grades/messages" -> ["topics", "grades", "messages"]
            string[] parts = request.Url.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);

            if (parts.Length == 1 && parts[0] == "topics")
            {
                if (request.HttpMethod == "GET")
                    ListTopics(response, client, what);
                else
                    NotAllowed(response, "GET", client, what);
            }
            else if (parts.Length == 3 && parts[0] == "topics" && parts[2] == "messages")
            {
                if (request.HttpMethod == "POST")
                    await PublishAsync(request, response, parts[1], client, what);
                else
                    NotAllowed(response, "POST", client, what);
            }
            else if (parts.Length == 3 && parts[0] == "topics" && parts[2] == "stream")
            {
                if (request.HttpMethod == "GET")
                    await StreamAsync(request, response, parts[1], client, what);
                else
                    NotAllowed(response, "GET", client, what);
            }
            else
            {
                Fail(response, 404, "no such address; see GET /topics", client, what, null);
            }
        }
        catch (Exception e)
        {
            // A bug or a broken connection: log it, answer 500 if we still can, and keep running.
            Log.Write(client, what, null, 0, $"500 {e.GetType().Name}: {e.Message}");
            try
            {
                response.StatusCode = 500;
                response.Close();
            }
            catch (Exception)
            {
                // the client is already gone
            }
        }
    }

    // POST /topics/{topic}/messages
    private async Task PublishAsync(HttpListenerRequest request, HttpListenerResponse response, string topic, string client, string what)
    {
        // Task 3: who is asking? The token comes in the header Authorization: Bearer <token>.
        string authorization = request.Headers["Authorization"];
        Publisher publisher = _tokens.Find(authorization);
        if (publisher == null)
        {
            response.AddHeader("WWW-Authenticate", "Bearer");    // says how to log in
            string why = authorization == null ? "no token" : "unknown token";
            Fail(response, 401, why + "; send Authorization: Bearer <token>", client, what, topic);
            return;
        }
        if (!MessageBroker.IsValidTopic(topic))
        {
            Fail(response, 400, "a topic name has 1-40 characters: a-z, 0-9, - and _", client, what, topic);
            return;
        }
        if (!publisher.MayPublishTo(topic))
        {
            Fail(response, 403, $"{publisher.Name} may not publish to {topic}", client, what, topic);
            return;
        }
        if (request.ContentType == null || !request.ContentType.StartsWith("application/json"))
        {
            Fail(response, 415, "send the message as JSON, with Content-Type: application/json", client, what, topic);
            return;
        }
        if (request.ContentLength64 > MaxRequestBytes)
        {
            Fail(response, 413, $"a request has at most {MaxRequestBytes} bytes", client, what, topic);
            return;
        }

        string json;
        using (StreamReader reader = new StreamReader(request.InputStream, Encoding.UTF8))
        {
            json = await reader.ReadToEndAsync();
        }

        // The publisher sends only "sender" and "body"; the broker adds id, topic and time.
        Message sent = ReadJson(json);
        string problem = sent == null ? "send JSON like {\"sender\":\"ana\",\"body\":\"hello\"}" : MessageBroker.CheckMessage(sent.Sender, sent.Body);
        if (problem != null)
        {
            Fail(response, 400, problem, client, what, topic);
            return;
        }

        Message message = _broker.Publish(topic, sent.Sender, sent.Body);
        Log.Write(client, what, topic, message.Id, $"202 Accepted (token of {publisher.Name})");
        Send(response, 202, message);
    }

    // GET /topics/{topic}/stream, or /topics/{topic}/stream?after=16 to also get the messages after 16
    private async Task StreamAsync(HttpListenerRequest request, HttpListenerResponse response, string topic, string client, string what)
    {
        if (!MessageBroker.IsValidTopic(topic))
        {
            Fail(response, 400, "a topic name has 1-40 characters: a-z, 0-9, - and _", client, what, topic);
            return;
        }

        long? after = null;
        string afterText = request.QueryString["after"];
        if (afterText != null)
        {
            if (!long.TryParse(afterText, out long value) || value < 0)
            {
                Fail(response, 400, "after is a message id: 0, 1, 2, ...", client, what, topic);
                return;
            }
            after = value;
        }

        Subscriber subscriber = _broker.Subscribe(topic, after, client);
        long current = 0;
        try
        {
            response.StatusCode = 200;
            response.ContentType = "application/x-ndjson; charset=utf-8";    // one JSON message per line
            response.SendChunked = true;                                       // no Content-Length: this answer has no end
            response.AddHeader("X-Last-Id", subscriber.StartAfter.ToString()); // the last id when it subscribed
            await response.OutputStream.WriteAsync(new byte[] { (byte)'\n' }); // an empty line sends the headers now; subscribers skip it
            Log.Write(client, what, topic, 0, after == null ? "200 OK, subscribed" : $"200 OK, subscribed, after #{after}");

            // The mailbox gets messages from the delivery task; this loop writes them into the open answer.
            await foreach (Message message in subscriber.Mailbox.Reader.ReadAllAsync())
            {
                current = message.Id;
                byte[] line = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(message) + "\n");
                await response.OutputStream.WriteAsync(line);
                await response.OutputStream.FlushAsync();
                Log.Write(client, "deliver", topic, message.Id, "ok");
                current = 0;
            }
        }
        catch (Exception e) when (e is HttpListenerException || e is IOException || e is ObjectDisposedException)
        {
            // We can no longer write to it: the subscriber is gone. The others are not affected.
            Log.Write(client, "deliver", topic, current, "failed: subscriber gone, forgotten");
        }
        finally
        {
            _broker.Unsubscribe(subscriber);
            response.Abort();
        }
    }

    // GET /topics
    private void ListTopics(HttpListenerResponse response, string client, string what)
    {
        List<TopicInfo> topics = _broker.ListTopics();
        Log.Write(client, what, null, 0, $"200 OK, {topics.Count} topics");
        Send(response, 200, topics);
    }

    // The JSON as a message, or null when it is not valid JSON.
    private static Message ReadJson(string json)
    {
        try
        {
            return JsonConvert.DeserializeObject<Message>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static void NotAllowed(HttpListenerResponse response, string allowed, string client, string what)
    {
        response.AddHeader("Allow", allowed);
        Fail(response, 405, "use " + allowed, client, what, null);
    }

    // Logs a request the broker cannot accept and answers it with an error.
    private static void Fail(HttpListenerResponse response, int status, string error, string client, string what, string topic)
    {
        Log.Write(client, what, topic, 0, $"{status} {(HttpStatusCode)status}: {error}");
        Send(response, status, new { error = error });
    }

    // Status code, Content-Type, body: the whole answer, then close it.
    private static void Send(HttpListenerResponse response, int status, object data)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(data));
        response.StatusCode = status;
        response.ContentType = "application/json; charset=utf-8";
        response.ContentLength64 = bytes.Length;
        response.OutputStream.Write(bytes, 0, bytes.Length);
        response.Close();
    }
}
