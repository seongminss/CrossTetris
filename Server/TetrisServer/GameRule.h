#pragma once

#include "Packet.h"

// 십자 투영 테트리스의 규칙 중 서버가 알아야 하는 것만 모아 둔다.
// 블록 이동·회전·줄 판정은 클라이언트가 하고, 서버는 '받은 값이 규칙 안에 있는지' 와 '공격량' 만 계산한다.
namespace GameRule
{
	// 우물 크기 : 9 x 9 바닥 중 + 모양 (A판 9x3, B판 3x9, 가운데 3x3 공유), 높이 15
	const int WELL_SIZE = 9;
	const int ARM_BEGIN = 3;	// 가운데 3칸의 시작 (3, 4, 5)
	const int ARM_END = 5;
	const int WELL_HEIGHT = 15;
	const int SPAWN_MARGIN = 5;	// 꼭대기 위로 블록이 걸칠 수 있는 여유 칸
	const int COLUMN_COUNT = 45;	// + 모양 바닥의 칸 수 = 27 + 27 - 9

	const int PIECE_TYPE_COUNT = 8;	// I, O, T, L, S, 삼각대, 나선 A, 나선 B

	// 공격 규칙 (기획서 '바꾼 공격량')
	const int ATTACK_PER_SINGLE_LAYER = 1;	// 한 면만 꽉 찬 층
	const int ATTACK_PER_DOUBLE_LAYER = 3;	// 두 면이 같은 층에서 동시에 꽉 참
	const int ATTACK_PER_CHAIN = 1;			// 연쇄마다 +1
	const int GARBAGE_BLOCKS_PER_ATTACK = 6;	// 공격 1 = 쓰레기 블록 6개

	// (x, z) 가 + 모양 우물 안인가
	inline bool IsWellColumn(int x_, int z_)
	{
		if (x_ < 0 || x_ >= WELL_SIZE || z_ < 0 || z_ >= WELL_SIZE)
		{
			return false;
		}

		bool inPlateA = (ARM_BEGIN <= z_ && z_ <= ARM_END);	// 가로로 긴 A판
		bool inPlateB = (ARM_BEGIN <= x_ && x_ <= ARM_END);	// 세로로 긴 B판
		return inPlateA || inPlateB;
	}

	// 기둥 번호(0~44) : z 를 바깥, x 를 안쪽으로 돌면서 우물 안 칸에만 번호를 붙인다.
	// 클라이언트도 같은 순서로 번호를 매겨야 쓰레기 블록 위치가 맞는다.
	inline int ColumnIndex(int x_, int z_)
	{
		int index = 0;
		for (int z = 0; z < WELL_SIZE; ++z)
		{
			for (int x = 0; x < WELL_SIZE; ++x)
			{
				if (IsWellColumn(x, z) == false)
				{
					continue;
				}

				if (x == x_ && z == z_)
				{
					return index;
				}
				++index;
			}
		}
		return -1;
	}

	inline bool IsValidCell(const BLOCK_CELL& cell_)
	{
		if (IsWellColumn(cell_.X, cell_.Z) == false)
		{
			return false;
		}

		return 0 <= cell_.Y && cell_.Y < WELL_HEIGHT + SPAWN_MARGIN;
	}

	// 이번 고정으로 상대에게 보낼 공격량 (층 단위)
	inline int CalcAttack(int clearSingle_, int clearDouble_, int chainCount_)
	{
		if (clearSingle_ + clearDouble_ == 0)
		{
			return 0;
		}

		return clearSingle_ * ATTACK_PER_SINGLE_LAYER
			+ clearDouble_ * ATTACK_PER_DOUBLE_LAYER
			+ chainCount_ * ATTACK_PER_CHAIN;
	}
}
