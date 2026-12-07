public static class GameSession
{
    public static string UserID = "";
    public static string Nickname = "";
    public static int RoomNumber = -1;
    public static string RoomTitle = "";
    public static long UserUUID = -1;
    public static string ServerIP = Client.DEFAULT_IP;

    public static bool IsLoggedIn
    {
        get { return UserUUID >= 0 && Client.TCP.IsConnected; }
    }

    public static void Clear()
    {
        RoomState.Reset();
        UserID = "";
        Nickname = "";
        RoomNumber = -1;
        RoomTitle = "";
        UserUUID = -1;
    }
}
