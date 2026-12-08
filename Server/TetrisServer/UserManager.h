#pragma once
#include <unordered_map>
#include <string>
#include <vector>

#include "ErrorCode.h"
#include "User.h"

// 접속 번호로 User 를 찾고, 로그인한 ID 로 접속 번호를 찾는다. (수업 Ver.6 UserManager 와 같은 구조)
class UserManager
{
public:
	UserManager() = default;
	~UserManager() = default;

	void Init(const INT32 maxUserCount_)
	{
		mMaxUserCnt = maxUserCount_;
		mUserObjPool = std::vector<User*>(mMaxUserCnt);

		for (auto i = 0; i < mMaxUserCnt; i++)
		{
			mUserObjPool[i] = new User();
			mUserObjPool[i]->Init(i);
		}
	}

	INT32 GetCurrentUserCnt() { return mCurrentUserCnt; }

	INT32 GetMaxUserCnt() { return mMaxUserCnt; }

	// 로그인 완료 : 상태를 LOGIN 으로 바꾸고 ID 를 등록한다.
	// [수업 코드 수정] 수업 GameServer04 는 SetLogin 만 하고 등록을 안 해서 중복 로그인 검사가 동작하지 않았다.
	ERROR_CODE AddUser(const char* userID_, const char* nickname_, int clientIndex_)
	{
		if (FindUserIndexByID(userID_) != -1)
		{
			return ERROR_CODE::LOGIN_USER_ALREADY;
		}

		mUserObjPool[clientIndex_]->SetLogin(userID_, nickname_);
		mUserIDDictionary.insert(std::pair<std::string, int>(userID_, clientIndex_));
		++mCurrentUserCnt;

		return ERROR_CODE::NONE;
	}

	INT32 FindUserIndexByID(const char* userID_)
	{
		if (auto res = mUserIDDictionary.find(userID_); res != mUserIDDictionary.end())
		{
			return (*res).second;
		}

		return -1;
	}

	// 접속 종료 : 로그인했던 유저면 등록을 지우고 인원을 줄인다.
	void DeleteUserInfo(User* user_)
	{
		if (user_->GetDomainState() != User::DOMAIN_STATE::NONE)
		{
			mUserIDDictionary.erase(user_->GetUserId());

			if (mCurrentUserCnt > 0)
			{
				--mCurrentUserCnt;
			}
		}

		user_->Clear();
	}

	// 로그인한 유저마다 func_(User*) 를 부른다
	template <typename Func>
	void ForEachLoginUser(Func func_)
	{
		for (auto pUser : mUserObjPool)
		{
			if (pUser->GetDomainState() != User::DOMAIN_STATE::NONE)
			{
				func_(pUser);
			}
		}
	}

	User* GetUserByConnIdx(INT32 clientIndex_)
	{
		if (clientIndex_ < 0 || clientIndex_ >= mMaxUserCnt)
		{
			return nullptr;
		}

		return mUserObjPool[clientIndex_];
	}


private:
	INT32 mMaxUserCnt = 0;
	INT32 mCurrentUserCnt = 0;

	std::vector<User*> mUserObjPool;
	std::unordered_map<std::string, int> mUserIDDictionary;
};
