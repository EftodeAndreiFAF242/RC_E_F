// Lab 4: one message of a topic, as it is sent, kept and saved.
using Newtonsoft.Json;

namespace BrokerCore;

public class Message
{
    // [JsonProperty] gives the JSON field its name from the lab sheet: "id", not "Id".
    [JsonProperty("id")]
    public long Id { get; set; }

    [JsonProperty("topic")]
    public string Topic { get; set; }

    [JsonProperty("sender")]
    public string Sender { get; set; }

    [JsonProperty("body")]
    public string Body { get; set; }

    // Always UTC; each subscriber shows it in its own local time.
    [JsonProperty("time")]
    public DateTime Time { get; set; }
}
