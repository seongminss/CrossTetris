#include "GameServer.h"
#include <string>
#include <iostream>

const UINT16 SERVER_PORT = 11021;
const UINT16 MAX_CLIENT = 32;			//총 접속할수 있는 클라이언트 수 (방은 이 절반)
const UINT32 MAX_IO_WORKER_THREAD = 4;	//쓰레드 풀에 넣을 쓰레드 수

int main()
{
	// 소스는 UTF-8 로 컴파일한다(/utf-8). 콘솔도 UTF-8 로 맞춰야 한글 로그가 깨지지 않는다.
	SetConsoleOutputCP(CP_UTF8);

	GameServer server;

	//소켓을 초기화
	server.Init(MAX_IO_WORKER_THREAD);

	//소켓과 서버 주소를 연결하고 등록 시킨다.
	server.BindandListen(SERVER_PORT);

	if (server.Run(MAX_CLIENT) == false)
	{
		printf("서버 시작 실패. MySQL(db_config.ini 의 접속 정보)과 Memurai(Redis)가 켜져 있는지 확인하세요.\n");
		return 1;
	}

	printf("십자 투영 테트리스 서버 시작. 포트(%d). 종료하려면 quit 입력\n", SERVER_PORT);
	while (true)
	{
		std::string inputCmd;
		if (!std::getline(std::cin, inputCmd))
		{
			// 콘솔 입력이 없는 환경(백그라운드 실행 등)에서는 계속 실행한다
			std::this_thread::sleep_for(std::chrono::seconds(1));
			continue;
		}

		if (inputCmd == "quit")
		{
			break;
		}
	}

	server.End();
	return 0;
}
