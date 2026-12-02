// Lab 4: this computer's IPv4 addresses, to tell the other laptop where the broker is.
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace BrokerCore;

public static class Addresses
{
    // "Wi-Fi 10.231.137.45, vEthernet (WSL) 172.31.192.1": the Wi-Fi one is for the other laptop.
    public static string List()
    {
        List<string> found = new List<string>();
        foreach (NetworkInterface card in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (card.OperationalStatus != OperationalStatus.Up || card.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;

            foreach (UnicastIPAddressInformation address in card.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                    found.Add(card.Name + " " + address.Address);
            }
        }
        return found.Count == 0 ? "no network" : string.Join(", ", found);
    }
}
