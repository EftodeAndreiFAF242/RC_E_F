// Lab 4: who may publish, and to which topics, read from tokens.json (Task 3).
using System.Security.Cryptography;
using Newtonsoft.Json;

namespace BrokerCore;

public class Publisher
{
    [JsonProperty("token")]
    public string Token { get; set; }

    [JsonProperty("publisher")]
    public string Name { get; set; }

    // The topics this publisher may publish to; "*" means every topic.
    [JsonProperty("topics")]
    public List<string> Topics { get; set; }

    public bool MayPublishTo(string topic)
    {
        return Topics.Contains(topic) || Topics.Contains("*");
    }
}

public class Tokens
{
    private readonly List<Publisher> _publishers;

    private Tokens(List<Publisher> publishers)
    {
        _publishers = publishers;
    }

    public int Count
    {
        get { return _publishers.Count; }
    }

    // Reads the file; the first time, makes it with three publishers and random tokens.
    public static Tokens Load(string path)
    {
        if (!File.Exists(path))
        {
            List<Publisher> made = new List<Publisher>
            {
                new Publisher { Token = NewToken(), Name = "teacher", Topics = new List<string> { "grades", "news" } },
                new Publisher { Token = NewToken(), Name = "ana", Topics = new List<string> { "news" } },
                new Publisher { Token = NewToken(), Name = "admin", Topics = new List<string> { "*" } }
            };
            File.WriteAllText(path, JsonConvert.SerializeObject(made, Formatting.Indented));
        }

        List<Publisher> publishers = JsonConvert.DeserializeObject<List<Publisher>>(File.ReadAllText(path));
        return new Tokens(publishers);
    }

    // "Bearer 3f9a..." -> its publisher, or null when there is no token or it is unknown.
    public Publisher Find(string authorization)
    {
        const string scheme = "Bearer ";
        if (authorization == null || !authorization.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
            return null;

        string token = authorization.Substring(scheme.Length).Trim();
        return _publishers.Find(p => p.Token == token);
    }

    // 8 random bytes as 16 hex digits: nobody can guess it (as in Lecture 8).
    private static string NewToken()
    {
        return Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLower();
    }
}
