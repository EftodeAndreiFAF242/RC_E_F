// Lab 4: keeps every topic on disk, one file each, data/<topic>.json (Task 2).
using Newtonsoft.Json;

namespace BrokerCore;

public class Storage
{
    private readonly string _folder;

    public Storage(string folder)
    {
        _folder = folder;
        Directory.CreateDirectory(folder);
    }

    public string Folder
    {
        get { return Path.GetFullPath(_folder); }
    }

    // Reads every topic that was saved before the restart.
    public List<Topic> LoadAll()
    {
        List<Topic> topics = new List<Topic>();
        foreach (string path in Directory.GetFiles(_folder, "*.json"))
        {
            string name = Path.GetFileNameWithoutExtension(path);
            if (!MessageBroker.IsValidTopic(name))
                continue;    // not one of our files

            List<Message> messages = JsonConvert.DeserializeObject<List<Message>>(File.ReadAllText(path));
            Topic topic = new Topic(name);
            topic.Messages.AddRange(messages);
            topics.Add(topic);
        }
        return topics;
    }

    // Writes the whole topic to a temporary file, then puts it in the place of the old one.
    public void Save(Topic topic)
    {
        string path = Path.Combine(_folder, topic.Name + ".json");
        string temp = path + ".tmp";
        string json = JsonConvert.SerializeObject(topic.Messages, Formatting.Indented);

        using (FileStream file = new FileStream(temp, FileMode.Create, FileAccess.Write))
        using (StreamWriter writer = new StreamWriter(file))
        {
            writer.Write(json);
            writer.Flush();
            file.Flush(true);    // really on the disk, not only in the Windows cache
        }

        // A rename on the same disk is one step: a broker killed here leaves the old file or the new one, never half of one.
        File.Move(temp, path, true);
    }
}
