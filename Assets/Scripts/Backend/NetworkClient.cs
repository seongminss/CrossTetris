using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

[StructLayout(LayoutKind.Sequential, Pack = 1, Size = 5)]
public struct PacketBase
{
    public ushort length;
    public ushort packet_id;
    public byte type;
}

public struct Packet
{
    public PacketBase pbase;
    public byte[] data;
}

public class NetworkClient
{
    public const int HEADER_SIZE = 5;
    public const int CONNECT_TIMEOUT_MS = 3000;

    private Socket socket;
    private SynchronizationContext synchronizationContext;
    private readonly List<IPacketReceiver> packetReceivers = new List<IPacketReceiver>();
    private readonly object socketLock = new object();

    public event Action OnDisconnect;

    public bool IsConnected
    {
        get { lock (socketLock) { return socket != null; } }
    }

    public bool Connect(string ip, int port)
    {
        Close();
        synchronizationContext = SynchronizationContext.Current;

        Socket newSocket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            IAsyncResult result = newSocket.BeginConnect(new IPEndPoint(IPAddress.Parse(ip), port), null, null);
            if (!result.AsyncWaitHandle.WaitOne(CONNECT_TIMEOUT_MS))
            {
                newSocket.Close();
                return false;
            }
            newSocket.EndConnect(result);
        }
        catch
        {
            newSocket.Dispose();
            return false;
        }
        newSocket.NoDelay = true;

        lock (socketLock)
        {
            socket = newSocket;
        }

        Thread thread = new Thread(() => ReadTcpDataThread(newSocket));
        thread.IsBackground = true;
        thread.Start();
        return true;
    }

    private void ReadTcpDataThread(Socket readSocket)
    {
        byte[] header = new byte[HEADER_SIZE];
        while (true)
        {
            if (!ReceiveAll(readSocket, header, HEADER_SIZE))
            {
                break;
            }

            PacketBase packetBase;
            packetBase.length = BitConverter.ToUInt16(header, 0);
            packetBase.packet_id = BitConverter.ToUInt16(header, 2);
            packetBase.type = header[4];
            if (packetBase.length < HEADER_SIZE)
            {
                break;
            }

            byte[] body = new byte[packetBase.length - HEADER_SIZE];
            if (!ReceiveAll(readSocket, body, body.Length))
            {
                break;
            }

            Packet packet;
            packet.pbase = packetBase;
            packet.data = body;
            RunOnMainThread(() => HandlePacket(packet));
        }
        Disconnect(readSocket);
    }

    private static bool ReceiveAll(Socket readSocket, byte[] buffer, int count)
    {
        int offset = 0;
        while (offset < count)
        {
            int received;
            try
            {
                received = readSocket.Receive(buffer, offset, count - offset, SocketFlags.None);
            }
            catch
            {
                return false;
            }
            if (received <= 0)
            {
                return false;
            }
            offset += received;
        }
        return true;
    }

    private void RunOnMainThread(Action action)
    {
        if (synchronizationContext != null)
        {
            synchronizationContext.Post(_ => action(), null);
        }
        else
        {
            action();
        }
    }

    private void HandlePacket(Packet packet)
    {
        IPacketReceiver[] receivers = packetReceivers.ToArray();
        for (int i = 0; i < receivers.Length; i++)
        {
            receivers[i].OnPacketReceived(packet);
        }
    }

    private void SendData(E_PACKET packetId, byte[] data)
    {
        int size = data.Length + HEADER_SIZE;
        byte[] buff = new byte[size];
        Buffer.BlockCopy(BitConverter.GetBytes((ushort)size), 0, buff, 0, 2);
        Buffer.BlockCopy(BitConverter.GetBytes((ushort)packetId), 0, buff, 2, 2);
        Buffer.BlockCopy(data, 0, buff, HEADER_SIZE, data.Length);

        Socket sendSocket;
        lock (socketLock)
        {
            sendSocket = socket;
        }
        if (sendSocket == null)
        {
            return;
        }

        try
        {
            sendSocket.Send(buff);
        }
        catch
        {
            Disconnect(sendSocket);
        }
    }

    public void SendPacket2(E_PACKET packetId, object packet)
    {
        int size = Marshal.SizeOf(packet);
        byte[] data = new byte[size];
        IntPtr ptr = Marshal.AllocHGlobal(size);
        try
        {
            Marshal.StructureToPtr(packet, ptr, false);
            Marshal.Copy(ptr, data, 0, size);
        }
        finally
        {
            Marshal.FreeHGlobal(ptr);
        }
        SendData(packetId, data);
    }

    public void SendEmpty(E_PACKET packetId)
    {
        SendData(packetId, new byte[0]);
    }

    public void AddPacketReceiver(IPacketReceiver item)
    {
        if (!packetReceivers.Contains(item))
        {
            packetReceivers.Add(item);
        }
    }

    public void RemovePacketReceiver(IPacketReceiver item)
    {
        packetReceivers.Remove(item);
    }

    private void Disconnect(Socket target)
    {
        lock (socketLock)
        {
            if (socket != target)
            {
                return;
            }
            socket = null;
        }
        target.Dispose();
        RunOnMainThread(() => OnDisconnect?.Invoke());
    }

    public void Close()
    {
        Socket target;
        lock (socketLock)
        {
            target = socket;
            socket = null;
        }
        if (target != null)
        {
            try { target.Shutdown(SocketShutdown.Both); } catch { }
            target.Dispose();
        }
    }
}
