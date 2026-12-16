"""
CrossTetris NPC 봇 - 상대 없이 멀티플레이 패킷 송수신을 검수할 때 쓴다.

하는 일
  1. 회원가입(이미 있으면 무시) -> 로그인 -> 방 만들기 ("NPC 대전방")
  2. 오른쪽 발판 위로 위치를 보내고 준비(READY)
     -> 에디터에서 그 방에 들어가 왼쪽 발판을 밟으면 카운트다운 -> 테트리스 씬
  3. 게임이 시작되면 일정 간격으로 블록 고정(PIECE_LOCK_REQUEST)을 보낸다
     - 몇 번에 한 번은 '한 면 1줄 지움'으로 보내 상대에게 공격(쓰레기 블록)을 보낸다
     - 받을 쓰레기가 있으면 줄을 못 지운 고정에 쓰레기 기둥 번호를 실어 보낸다
     - 쌓인 높이가 꼭대기에 닿으면 GAME_OVER_REQUEST (봇이 진다)
  4. 받은 패킷을 전부 풀어서 출력한다 (상대 블록 고정, 게이지, 게임 결과 등)
  5. 게임이 끝나면 다시 발판에 서서 준비 -> 재대결 가능. Ctrl+C 로 종료

사용법
  python Tools/npc_bot.py                 # 기본값
  python Tools/npc_bot.py --interval 0.8 --attack-every 3
  python Tools/npc_bot.py --never-lose    # 봇이 꼭대기에 닿아도 지지 않음 (계속 바닥부터 다시 쌓음)
"""
import argparse
import random
import socket
import struct
import time

HEADER = struct.Struct("<HHB")  # PacketSize, PacketId, Type

# 패킷 번호 (Server/TetrisServer/Packet.h)
LOGIN_REQ, LOGIN_RES = 201, 202
REGISTER_REQ, REGISTER_RES = 203, 204
ROOM_ENTER_RES = 207
ROOM_NEW_USER, ROOM_USER_INFO = 208, 209
ROOM_CREATE_REQ, ROOM_CREATE_RES = 210, 211
ROOM_LEAVE_REQ, ROOM_LEAVE_USER = 215, 217
CHAT_REQ, CHAT_NOTIFY = 221, 223
READY_REQ, READY_NOTIFY = 231, 233
GAME_START, GAME_COUNTDOWN = 234, 235
PIECE_LOCK_REQ, PIECE_LOCK_NOTIFY = 241, 243
GARBAGE_GAUGE = 244
GAME_OVER_REQ, GAME_END = 251, 253
MOVE_REQ, MOVE_UPDATE = 271, 273

NAMES = {
    202: "LOGIN_RESPONSE", 204: "REGISTER_RESPONSE", 207: "ROOM_ENTER_RESPONSE",
    208: "ROOM_NEW_USER_NOTIFY", 209: "ROOM_USER_INFO_NOTIFY", 211: "ROOM_CREATE_RESPONSE",
    213: "ROOM_LIST_RESPONSE", 217: "ROOM_LEAVE_USER_NOTIFY", 223: "CHAT_NOTIFY",
    233: "GAME_READY_NOTIFY", 234: "GAME_START_NOTIFY", 235: "GAME_COUNTDOWN_NOTIFY",
    243: "PIECE_LOCK_NOTIFY", 244: "GARBAGE_GAUGE_UPDATE", 253: "GAME_END_NOTIFY",
    262: "RECORD_RESPONSE", 264: "USER_LIST_RESPONSE", 273: "PLAYER_MOVE_UPDATE",
}

WELL_HEIGHT = 15
COLUMN_COUNT = 45
MAX_GARBAGE_DROP = 30
CLIENT_COUNTDOWN_SEC = 3.0   # 테트리스 씬의 3초 카운트다운 동안은 보내지 않는다
PAD_RIGHT = (2.5, 1.05, 2.5, 0.0)

# 봇이 번갈아 놓는 자리 : + 모양 우물의 네 팔 끝에 가로/세로 I 블록 (x, z 칸 4개)
SLOTS = [
    [(0, 4), (1, 4), (2, 4), (3, 4)],
    [(5, 4), (6, 4), (7, 4), (8, 4)],
    [(4, 0), (4, 1), (4, 2), (4, 3)],
    [(4, 5), (4, 6), (4, 7), (4, 8)],
]


def fixed(text, size):
    raw = text.encode("utf-8")[: size - 1]
    return raw + b"\0" * (size - len(raw))


def cstr(raw):
    return raw.split(b"\0")[0].decode("utf-8", "replace")


class Bot:
    def __init__(self, args):
        self.args = args
        self.sock = socket.create_connection((args.host, args.port))
        self.sock.settimeout(0.05)
        self.buf = b""
        self.uuid = -1
        self.nick = args.nick
        self.playing = False
        self.lock_start = 0.0
        self.next_lock = 0.0
        self.heights = {}
        self.lock_count = 0
        self.score = 0
        self.lines = 0
        self.pending = 0
        self.sent_locks = 0
        self.recv_locks = 0
        self.rematch_time = 0.0
        self.next_pos = 0.0

    # ------------------------------------------------------------ 송수신
    def send(self, pid, body=b""):
        self.sock.sendall(HEADER.pack(HEADER.size + len(body), pid, 0) + body)

    def poll(self, sec):
        out = []
        end = time.time() + sec
        while True:
            try:
                data = self.sock.recv(65536)
                if not data:
                    raise ConnectionError("서버가 연결을 끊었습니다")
                self.buf += data
            except socket.timeout:
                pass
            while len(self.buf) >= HEADER.size:
                size, pid, _ = HEADER.unpack_from(self.buf)
                if len(self.buf) < size:
                    break
                out.append((pid, self.buf[HEADER.size:size]))
                self.buf = self.buf[size:]
            if time.time() >= end:
                return out

    def wait_for(self, pid, sec=2.0):
        end = time.time() + sec
        while time.time() < end:
            for p, body in self.poll(0.1):
                if p == pid:
                    return body
                self.handle(p, body)
        raise TimeoutError("%d 응답이 오지 않았습니다" % pid)

    def log(self, msg):
        print(time.strftime("%H:%M:%S"), msg, flush=True)

    # ------------------------------------------------------------ 입장 준비
    def login(self):
        a = self.args
        self.send(REGISTER_REQ, fixed(a.id, 33) + fixed(a.pw, 33) + fixed(a.nick, 37))
        res = struct.unpack_from("<h", self.wait_for(REGISTER_RES))[0]
        self.log("회원가입 결과 %d (이미 있는 계정이면 실패여도 괜찮음)" % res)

        self.send(LOGIN_REQ, fixed(a.id, 33) + fixed(a.pw, 33))
        body = self.wait_for(LOGIN_RES)
        res, self.uuid = struct.unpack_from("<Hq", body)
        if res != 0:
            raise RuntimeError("로그인 실패 %d" % res)
        self.nick = cstr(body[10:47]) or a.nick
        self.log("로그인 성공 uuid=%d 닉네임=%s" % (self.uuid, self.nick))

    def create_room(self):
        self.send(ROOM_CREATE_REQ, fixed(self.args.title, 61))
        body = self.wait_for(ROOM_CREATE_RES)
        res, room = struct.unpack_from("<hi", body)
        if res != 0:
            raise RuntimeError("방 만들기 실패 %d" % res)
        self.log("방 만들기 성공 : [%d번방] %s  <- 에디터 대기실에서 이 방에 들어오세요" % (room + 1, self.args.title))

    def stand_and_ready(self):
        self.send(MOVE_REQ, struct.pack("<ffff", *PAD_RIGHT))
        self.send(READY_REQ, b"\x01")
        self.log("오른쪽 발판에 서서 준비 완료. 왼쪽 발판을 밟으면 카운트다운이 시작됩니다")

    # ------------------------------------------------------------ 게임
    def start_game(self, body):
        seed, opp = struct.unpack_from("<Iq", body)
        self.log("== GAME_START seed=%d 상대=%s(uuid %d)" % (seed, cstr(body[12:49]), opp))
        self.playing = True
        self.heights = {}
        self.lock_count = self.score = self.lines = self.pending = 0
        self.sent_locks = self.recv_locks = 0
        self.lock_start = time.time() + CLIENT_COUNTDOWN_SEC
        self.next_lock = self.lock_start + self.args.interval

    def do_lock(self):
        slot = SLOTS[self.lock_count % len(SLOTS)]
        y = max(self.heights.get(c, 0) for c in slot)
        if y >= WELL_HEIGHT:
            if self.args.never_lose:
                self.heights = {}
                y = 0
            else:
                self.log(">> 봇 우물이 꼭대기에 닿음 -> GAME_OVER_REQUEST (봇 패배)")
                self.send(GAME_OVER_REQ, struct.pack("<I", self.score))
                self.playing = False
                return
        for c in slot:
            self.heights[c] = y + 1
        self.lock_count += 1

        single = 1 if self.args.attack_every > 0 and self.lock_count % self.args.attack_every == 0 else 0
        garbage = []
        if single:
            self.score += 100
            self.lines += 1
        elif self.pending > 0:
            garbage = [random.randrange(COLUMN_COUNT) for _ in range(min(self.pending, MAX_GARBAGE_DROP))]
            self.pending -= len(garbage)

        piece_type = 0  # I 블록
        cells = b"".join(struct.pack("<bbb", x, y, z) for x, z in slot)
        columns = bytes(garbage) + b"\0" * (MAX_GARBAGE_DROP - len(garbage))
        level = 1 + self.lines // 10
        body = (struct.pack("<B", piece_type) + cells + struct.pack("<BBBB", single, 0, 0, len(garbage))
                + columns + struct.pack("<IHB", self.score, self.lines, level))
        assert len(body) == 54
        self.send(PIECE_LOCK_REQ, body)
        self.sent_locks += 1
        what = "1줄 지움(공격)" if single else ("쓰레기 %d개 받음" % len(garbage) if garbage else "그냥 쌓기")
        self.log("<< PIECE_LOCK_REQUEST #%d y=%d %s score=%d" % (self.sent_locks, y, what, self.score))

    # ------------------------------------------------------------ 받은 패킷 출력
    def handle(self, pid, body):
        name = NAMES.get(pid, str(pid))
        if pid == MOVE_UPDATE:
            return  # 위치는 너무 많아서 출력하지 않는다
        if pid == ROOM_NEW_USER:
            uid = struct.unpack_from("<q", body)[0]
            if uid != self.uuid:
                self.log(">> %s %s 입장" % (name, cstr(body[8:45])))
                self.send(MOVE_REQ, struct.pack("<ffff", *PAD_RIGHT))  # 들어온 사람에게 내 위치를 보여 준다
            return
        if pid == ROOM_USER_INFO:
            self.log(">> %s %s" % (name, cstr(body[8:45])))
            return
        if pid == ROOM_LEAVE_USER:
            self.log(">> %s uuid=%d 퇴장" % (name, struct.unpack_from("<q", body)[0]))
            return
        if pid == READY_NOTIFY:
            uid, ready = struct.unpack_from("<qB", body)
            who = "봇" if uid == self.uuid else "상대"
            self.log(">> %s %s 준비=%d" % (name, who, ready))
            return
        if pid == GAME_COUNTDOWN:
            self.log(">> %s %d초 뒤 시작" % (name, body[0]))
            return
        if pid == GAME_START:
            self.start_game(body)
            return
        if pid == PIECE_LOCK_NOTIFY:
            uid, ptype = struct.unpack_from("<qB", body)
            cells = [struct.unpack_from("<bbb", body, 9 + 3 * i) for i in range(4)]
            single, dbl, chain, gcount = struct.unpack_from("<BBBB", body, 21)
            score, lines, level, attack = struct.unpack_from("<IHBH", body, 55)
            self.recv_locks += 1
            self.log(">> %s #%d 상대 블록 type=%d cells=%s 지움(한면%d 양면%d 연쇄%d) 쓰레기%d score=%d lines=%d lv=%d 이번공격=%d"
                     % (name, self.recv_locks, ptype, cells, single, dbl, chain, gcount, score, lines, level, attack))
            return
        if pid == GARBAGE_GAUGE:
            uid, pending = struct.unpack_from("<qH", body)
            if uid == self.uuid:
                self.pending = pending
            self.log(">> %s %s 받을 블록=%d" % (name, "봇" if uid == self.uuid else "상대", pending))
            return
        if pid == GAME_END:
            winner = struct.unpack_from("<q", body)[0]
            reason = body[45]
            self.playing = False
            self.log(">> %s 승자=%s(%s) 이유=%s | 봇이 보낸 고정 %d번, 받은 상대 고정 %d번"
                     % (name, cstr(body[8:45]), "봇" if winner == self.uuid else "상대",
                        "TOP_OUT" if reason == 0 else "LEAVE", self.sent_locks, self.recv_locks))
            self.rematch_time = time.time() + 6.0
            return
        if pid == CHAT_NOTIFY:
            return
        self.log(">> %s (%d바이트)" % (name, len(body)))

    # ------------------------------------------------------------ 메인 루프
    def run(self):
        self.login()
        self.create_room()
        self.stand_and_ready()
        end = time.time() + self.args.minutes * 60
        while time.time() < end:
            for pid, body in self.poll(0.05):
                self.handle(pid, body)
            now = time.time()
            if self.playing and now >= self.next_lock:
                self.next_lock = now + self.args.interval
                self.do_lock()
            if self.rematch_time and now >= self.rematch_time:
                self.rematch_time = 0.0
                self.stand_and_ready()
        self.log("시간이 다 되어 종료합니다")

    def close(self):
        try:
            self.send(ROOM_LEAVE_REQ)
            self.sock.close()
        except OSError:
            pass


def main():
    ap = argparse.ArgumentParser(description="CrossTetris NPC 봇")
    ap.add_argument("--host", default="127.0.0.1")
    ap.add_argument("--port", type=int, default=11021)
    ap.add_argument("--id", default="npcbot01")
    ap.add_argument("--pw", default="npc1234")
    ap.add_argument("--nick", default="NPC")
    ap.add_argument("--title", default="NPC 대전방")
    ap.add_argument("--interval", type=float, default=1.2, help="블록 고정 간격(초)")
    ap.add_argument("--attack-every", type=int, default=4, help="N번에 한 번 1줄 지움(공격). 0 이면 공격 안 함")
    ap.add_argument("--never-lose", action="store_true", help="봇이 꼭대기에 닿아도 지지 않음")
    ap.add_argument("--minutes", type=float, default=30, help="이 시간이 지나면 종료")
    args = ap.parse_args()

    bot = Bot(args)
    try:
        bot.run()
    except KeyboardInterrupt:
        print("종료")
    finally:
        bot.close()


if __name__ == "__main__":
    main()
