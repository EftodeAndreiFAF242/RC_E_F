// Lab 4, Part 1: shows the messages of one topic as they arrive; without a topic, lists the topics.
using System.Text;
using Newtonsoft.Json.Linq;

if (args.Length < 1 || args.Length > 2)
{
    Console.WriteLine("Usage: HttpSubscriber <broker address> [topic]");
    Console.WriteLine("  e.g. HttpSubscriber http://localhost:8080 grades     (without a topic: the list of topics)");
    return;
}
string address = args[0];

Console.OutputEncoding = Encoding.UTF8;

// The answer of a stream never ends, so no time limit here.
HttpClient client = new HttpClient();
client.BaseAddress = new Uri(address.TrimEnd('/') + "/");
client.Timeout = Timeout.InfiniteTimeSpan;

if (args.Length == 1)
{
    await ShowTopics(client);
    return;
}
string topic = args[1];

TimeSpan retryDelay = TimeSpan.FromSeconds(2);
long? lastId = null;    // the last message we know of; after a reconnect we ask for the ones after it

while (true)
{
    try
    {
        string path = $"topics/{topic}/stream" + (lastId == null ? "" : $"?after={lastId}");

        // ResponseHeadersRead: return as soon as the headers arrive, do not wait for the end of the body.
        using HttpResponseMessage response = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead);
        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"{(int)response.StatusCode} {response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
            if ((int)response.StatusCode < 500)
                return;    // our mistake: asking again will not help
        }
        else
        {
            if (lastId == null && response.Headers.TryGetValues("X-Last-Id", out IEnumerable<string> values))
                lastId = long.Parse(values.First());

            Console.WriteLine($"Subscribed to [{topic}] at {address}. Waiting for messages (Ctrl+C to stop).");

            // One JSON message per line, for as long as the answer stays open.
            using StreamReader reader = new StreamReader(await response.Content.ReadAsStreamAsync(), Encoding.UTF8);
            string line;
            while ((line = await reader.ReadLineAsync()) != null)
            {
                if (line.Trim() == "")
                    continue;

                JObject message = JObject.Parse(line);
                DateTime time = (DateTime)message["time"];
                Console.WriteLine($"[{message["topic"]}] {message["sender"]}: {message["body"]}   (#{message["id"]}, {time.ToLocalTime():HH:mm:ss})");
                lastId = (long)message["id"];
            }
            Console.WriteLine("The broker closed the stream.");
        }
    }
    catch (HttpRequestException e)
    {
        Console.WriteLine($"Broker unreachable: {e.Message}");
    }
    catch (IOException e)
    {
        Console.WriteLine($"Lost the broker: {e.Message}");
    }

    // GET only reads, so asking again is safe (Lecture 8, retry).
    Console.WriteLine($"Trying again in {retryDelay.TotalSeconds} s...");
    await Task.Delay(retryDelay);
}

// GET /topics: every topic, its size and its subscribers.
static async Task ShowTopics(HttpClient client)
{
    try
    {
        JArray topics = JArray.Parse(await client.GetStringAsync("topics"));
        Console.WriteLine($"{topics.Count} topics");
        foreach (JToken topic in topics)
            Console.WriteLine($"  {topic["topic"],-15} {topic["size"],6} messages {topic["subscribers"],4} subscribers");
    }
    catch (HttpRequestException e)
    {
        Console.WriteLine($"Broker unreachable: {e.Message}");
    }
}
