#pragma once

#include "./ServerNetwork/IOCPServer.h"
#include "PacketManager.h"
#include "Packet.h"

#include <memory>

// IOCP 네트워크 계층(ServerNetwork) 과 게임 로직(PacketManager) 을 잇는다. (수업 GameServer04 와 같은 구조)
// 아래 세 함수는 IOCP Worker 스레드에서 불린다. 로직은 직접 처리하지 않고 큐에 넣기만 한다.
class GameServer : public IOCPServer
{
public:
	GameServer() = default;
	virtual ~GameServer() = default;


	virtual void OnConnect(const UINT32 clientIndex_) override
	{
		printf("[OnConnect] 클라이언트: Index(%d)\n", clientIndex_);

		PacketInfo packet{ clientIndex_, (UINT16)PACKET_ID::SYS_USER_CONNECT, 0 };
		m_pPacketManager->PushSystemPacket(packet);
	}

	virtual void OnClose(const UINT32 clientIndex_) override
	{
		printf("[OnClose] 클라이언트: Index(%d)\n", clientIndex_);

		// 받기 버퍼는 여기서(소켓이 닫힌 직후) 비운다. 이 자리를 다음 접속이 이어받기 전이라 안전하다.
		m_pPacketManager->ResetUserPacketBuffer(clientIndex_);

		PacketInfo packet{ clientIndex_, (UINT16)PACKET_ID::SYS_USER_DISCONNECT, 0 };
		m_pPacketManager->PushSystemPacket(packet);
	}

	virtual void OnReceive(const UINT32 clientIndex_, const UINT32 size_, char* pData_) override
	{
		m_pPacketManager->ReceivePacketData(clientIndex_, size_, pData_);
	}

	bool Run(const UINT32 maxClient)
	{
		auto sendPacketFunc = [&](UINT32 clientIndex_, UINT32 packetSize, char* pSendPacket)
		{
			SendMsg(clientIndex_, packetSize, pSendPacket);
		};

		m_pPacketManager = std::make_unique<PacketManager>();
		m_pPacketManager->SendPacketFunc = sendPacketFunc;
		m_pPacketManager->Init(maxClient);

		if (m_pPacketManager->Run() == false)
		{
			return false;
		}

		return StartServer(maxClient);
	}

	void End()
	{
		m_pPacketManager->End();

		DestroyThread();
	}


private:
	std::unique_ptr<PacketManager> m_pPacketManager;
};
