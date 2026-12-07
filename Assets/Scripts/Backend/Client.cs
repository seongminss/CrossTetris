using UnityEngine;

public static class Client
{
    public const string DEFAULT_IP = "127.0.0.1";
    public const int PORT = 11021;

    public static readonly NetworkClient TCP = new NetworkClient();

    private static bool quitHooked;

    public static bool Start(string ip = DEFAULT_IP)
    {
        if (!quitHooked)
        {
            Application.quitting += Close;
            quitHooked = true;
        }
        if (TCP.IsConnected)
        {
            return true;
        }
        return TCP.Connect(ip, PORT);
    }

    public static void Close()
    {
        TCP.Close();
    }
}
