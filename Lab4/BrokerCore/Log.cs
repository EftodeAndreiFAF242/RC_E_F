// Lab 4: one line per request and per delivery, on the screen and in broker.log.
namespace BrokerCore;

public static class Log
{
    private const string FileName = "broker.log";

    // Requests come from many tasks at once: the lock keeps the lines whole and in one order.
    private static readonly object _lock = new object();

    // time | client | what | topic | message id | result
    public static void Write(string client, string what, string topic, long id, string result)
    {
        string idText = id > 0 ? "#" + id : "-";
        Line($"{DateTime.Now:HH:mm:ss.fff} | {client,-21} | {what,-28} | {topic ?? "-",-10} | {idText,-5} | {result}");
    }

    // A line about the broker itself (start, folders), with the date.
    public static void Info(string text)
    {
        Line($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} broker: {text}");
    }

    private static void Line(string line)
    {
        lock (_lock)
        {
            Console.WriteLine(line);
            File.AppendAllText(FileName, line + Environment.NewLine);
        }
    }
}
