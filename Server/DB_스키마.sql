-- 십자 투영 테트리스 : MySQL 스키마
-- 서버가 시작할 때 없으면 직접 만들기 때문에 꼭 실행할 필요는 없다. (RedisManager::CreateTables 와 같은 내용)

CREATE DATABASE IF NOT EXISTS tetris CHARACTER SET utf8mb4;
USE tetris;

CREATE TABLE IF NOT EXISTS `member` (
  `m_no` int unsigned NOT NULL AUTO_INCREMENT,
  `user_id` varchar(32) CHARACTER SET ascii COLLATE ascii_bin NOT NULL,
  `password` char(64) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `salt` char(16) CHARACTER SET ascii COLLATE ascii_general_ci NOT NULL,
  `nickname` varchar(36) NOT NULL,
  `created_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`m_no`),
  UNIQUE KEY `uq_member_user_id` (`user_id`),
  UNIQUE KEY `uq_member_nickname` (`nickname`)
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
CREATE TABLE IF NOT EXISTS `member_stat` (
  `m_no` int unsigned NOT NULL,
  `win` int unsigned NOT NULL DEFAULT '0',
  `lose` int unsigned NOT NULL DEFAULT '0',
  `best_score` int unsigned NOT NULL DEFAULT '0',
  PRIMARY KEY (`m_no`),
  CONSTRAINT `fk_stat_member` FOREIGN KEY (`m_no`) REFERENCES `member` (`m_no`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
CREATE TABLE IF NOT EXISTS `login_log` (
  `l_no` bigint unsigned NOT NULL AUTO_INCREMENT,
  `m_no` int unsigned NOT NULL,
  `login_time` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`l_no`),
  KEY `ix_login_member` (`m_no`,`login_time`),
  CONSTRAINT `fk_login_member` FOREIGN KEY (`m_no`) REFERENCES `member` (`m_no`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
CREATE TABLE IF NOT EXISTS `game_record` (
  `g_no` bigint unsigned NOT NULL AUTO_INCREMENT,
  `m_no1` int unsigned NOT NULL,
  `m_no2` int unsigned DEFAULT NULL,
  `is_npc` tinyint(1) NOT NULL DEFAULT '0',
  `winner_no` int unsigned DEFAULT NULL,
  `score1` int unsigned NOT NULL DEFAULT '0',
  `score2` int unsigned NOT NULL DEFAULT '0',
  `played_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`g_no`),
  KEY `ix_game_m1` (`m_no1`,`played_at`),
  KEY `ix_game_m2` (`m_no2`,`played_at`),
  CONSTRAINT `fk_game_m1` FOREIGN KEY (`m_no1`) REFERENCES `member` (`m_no`) ON DELETE CASCADE,
  CONSTRAINT `fk_game_m2` FOREIGN KEY (`m_no2`) REFERENCES `member` (`m_no`) ON DELETE CASCADE
) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;

-- 전적 + 승률 (승률은 저장하지 않고 승 · 패에서 계산)
CREATE OR REPLACE VIEW v_member_record AS
SELECT m.m_no, m.user_id, m.nickname, s.win, s.lose, s.best_score,
       IF(s.win + s.lose = 0, 0, ROUND(s.win * 100 / (s.win + s.lose), 2)) AS win_rate
FROM member m JOIN member_stat s ON s.m_no = m.m_no;
