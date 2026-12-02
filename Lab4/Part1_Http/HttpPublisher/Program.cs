// Lab 4, Part 1: publishes every line the user types to one topic, over HTTP.
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

if (args.Length != 3)
{
    Console.WriteLine("Usage: HttpPublisher <broker address> <topic> <your name>");
    Console.WriteLine("  e.g. HttpPublisher http://localhost:8080 grades teacher");
    return;
}
string address = args[0];
string topic = args[1];
string name = args[2];

Console.OutputEncoding = Encoding.UTF8;

// Lecture 8: a token is never written in the code; it comes from the keyboard.
Console.Write("Token (Enter for none): ");
string token = (Console.ReadLine() ?? "").Trim();

// One HttpClient for the whole program, with a time limit.
HttpClient client = new HttpClient();
client.BaseAddress = new Uri(address.TrimEnd('/') + "/");
client.Timeout = TimeSpan.FromSeconds(10);
if (token != "")
    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

Console.WriteLine($"Publishing to [{topic}] as {name}. Type a message and press Enter (Ctrl+C to stop).");

string line;
while ((line = Console.ReadLine()) != null)
{
    if (line.Trim() == "")
        continue;

    string json = JsonConvert.SerializeObject(new { sender = name, body = line });
    StringContent content = new StringContent(json, Encoding.UTF8, "application/json");
    try
    {
        HttpResponseMessage response = await client.PostAsync($"topics/{topic}/messages", content);
        string answer = await response.Content.ReadAsStringAsync();

        if (response.StatusCode == HttpStatusCode.Accepted)
            Console.WriteLine($"  #{JObject.Parse(answer)["id"]} accepted");
        else
            Console.WriteLine($"  {(int)response.StatusCode} {response.StatusCode}: {answer}");
    }
    catch (HttpRequestException e)
    {
        // No automatic retry: a POST sent twice could publish the message twice (Lecture 8).
        Console.WriteLine($"  broker unreachable ({e.Message}); not sent, type it again");
    }
    catch (TaskCanceledException)
    {
        Console.WriteLine($"  no answer in {client.Timeout.TotalSeconds} s; the message may or may not be published");
    }
}
