#pragma once

#define WIN32_LEAN_AND_MEAN
#include <windows.h>

#include <mysql.h>
#pragma comment(lib, "libmysql.lib")
#include <string>
#include <vector>
#include <fstream>
#include <cstdio>

// MySQL 접속 정보. 실행 파일 옆의 db_config.ini 를 읽는다. (없으면 아래 기본값)
//   host=127.0.0.1
//   port=3306
//   user=root
//   password=...
//   database=tetris
struct MySQLConfig
{
	std::string Host = "127.0.0.1";
	UINT16 Port = 3306;
	std::string User = "root";
	std::string Password;
	std::string Database = "tetris";

	bool Load(const std::string& path_)
	{
		std::ifstream file(path_);
		if (file.is_open() == false)
		{
			return false;
		}

		std::string line;
		while (std::getline(file, line))
		{
			while (line.empty() == false && (line.back() == '\r' || line.back() == ' '))
			{
				line.pop_back();
			}
			auto pos = line.find('=');
			if (line.empty() || line[0] == '#' || pos == std::string::npos)
			{
				continue;
			}

			std::string key = line.substr(0, pos);
			std::string value = line.substr(pos + 1);
			if (key == "host") Host = value;
			else if (key == "port") Port = (UINT16)atoi(value.c_str());
			else if (key == "user") User = value;
			else if (key == "password") Password = value;
			else if (key == "database") Database = value;
		}
		return true;
	}

	// 실행 파일이 있는 폴더의 db_config.ini
	static std::string DefaultPath()
	{
		char path[MAX_PATH] = { 0, };
		GetModuleFileNameA(nullptr, path, MAX_PATH);
		std::string dir = path;
		auto pos = dir.find_last_of("\\/");
		return (pos == std::string::npos ? std::string() : dir.substr(0, pos + 1)) + "db_config.ini";
	}
};


// MySQL C API 를 얇게 감싼 연결 하나. DB 스레드 하나만 쓴다. (연결 하나를 여러 스레드가 같이 쓰면 안 된다)
class MySQLConn
{
public:
	typedef std::vector<std::vector<std::string>> Rows;

	static const unsigned int ERR_DUPLICATE = 1062;	// UNIQUE 키 중복

	MySQLConn() = default;
	~MySQLConn() { Close(); }

	bool Connect(const MySQLConfig& config_)
	{
		mConfig = config_;
		Close();

		mConn = mysql_init(nullptr);
		if (mConn == nullptr)
		{
			return false;
		}

		// 닉네임 · 방 제목이 UTF-8 이므로 연결도 utf8mb4 로 맞춘다
		mysql_options(mConn, MYSQL_SET_CHARSET_NAME, "utf8mb4");

		if (mysql_real_connect(mConn, mConfig.Host.c_str(), mConfig.User.c_str(), mConfig.Password.c_str(),
			nullptr, mConfig.Port, nullptr, 0) == nullptr)
		{
			printf("[MySQL] 접속 실패 : %s\n", mysql_error(mConn));
			return false;
		}

		// DB 가 없으면 만든다 (이름은 설정 파일에서 온 것이라 영문 · 숫자 · _ 만 허용)
		for (char c : mConfig.Database)
		{
			if (isalnum((unsigned char)c) == 0 && c != '_')
			{
				printf("[MySQL] database 이름이 올바르지 않습니다 : %s\n", mConfig.Database.c_str());
				return false;
			}
		}
		if (RunRaw("CREATE DATABASE IF NOT EXISTS `" + mConfig.Database + "` CHARACTER SET utf8mb4") == false
			|| mysql_select_db(mConn, mConfig.Database.c_str()) != 0)
		{
			printf("[MySQL] DB 선택 실패 : %s\n", mysql_error(mConn));
			return false;
		}
		return true;
	}

	void Close()
	{
		if (mConn != nullptr)
		{
			mysql_close(mConn);
			mConn = nullptr;
		}
	}

	// 결과가 없는 문장 (INSERT · UPDATE · DDL)
	bool Execute(const std::string& sql_)
	{
		if (Run(sql_) == false)
		{
			return false;
		}
		// 혹시 결과가 딸려 왔으면 비운다
		if (MYSQL_RES* res = mysql_store_result(mConn))
		{
			mysql_free_result(res);
		}
		return true;
	}

	// SELECT. NULL 은 빈 문자열로 온다
	bool Query(const std::string& sql_, Rows& rows_)
	{
		rows_.clear();
		if (Run(sql_) == false)
		{
			return false;
		}

		MYSQL_RES* res = mysql_store_result(mConn);
		if (res == nullptr)
		{
			return mysql_field_count(mConn) == 0;
		}

		unsigned int columns = mysql_num_fields(res);
		while (MYSQL_ROW row = mysql_fetch_row(res))
		{
			std::vector<std::string> values;
			for (unsigned int i = 0; i < columns; ++i)
			{
				values.push_back(row[i] != nullptr ? row[i] : "");
			}
			rows_.push_back(values);
		}
		mysql_free_result(res);
		return true;
	}

	// 문자열을 SQL 에 넣기 전에 반드시 거친다 (SQL 인젝션 방지). 따옴표는 붙여 주지 않는다
	std::string Escape(const char* text_)
	{
		size_t length = strlen(text_);
		std::string buffer(length * 2 + 1, '\0');
		unsigned long written = mysql_real_escape_string(mConn, &buffer[0], text_, (unsigned long)length);
		buffer.resize(written);
		return buffer;
	}

	unsigned int LastErrno() { return mConn != nullptr ? mysql_errno(mConn) : 0; }
	const char* LastError() { return mConn != nullptr ? mysql_error(mConn) : ""; }
	UINT64 LastInsertId() { return mConn != nullptr ? (UINT64)mysql_insert_id(mConn) : 0; }
	UINT64 AffectedRows() { return mConn != nullptr ? (UINT64)mysql_affected_rows(mConn) : 0; }


private:
	bool RunRaw(const std::string& sql_)
	{
		return mConn != nullptr && mysql_real_query(mConn, sql_.c_str(), (unsigned long)sql_.size()) == 0;
	}

	// 오래 쉬어서 연결이 끊겼으면 한 번 다시 붙어서 재시도한다
	bool Run(const std::string& sql_)
	{
		if (RunRaw(sql_))
		{
			return true;
		}

		unsigned int code = LastErrno();
		const unsigned int SERVER_GONE = 2006, SERVER_LOST = 2013;
		if (mConn == nullptr || code == SERVER_GONE || code == SERVER_LOST)
		{
			printf("[MySQL] 연결이 끊겨 다시 접속합니다\n");
			if (Connect(mConfig) && RunRaw(sql_))
			{
				return true;
			}
		}
		return false;
	}

	MYSQL* mConn = nullptr;
	MySQLConfig mConfig;
};
