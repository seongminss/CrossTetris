using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

// 월드를 돌아다니는 봇 NPC. 틱(TICK 초)마다 이동 목표를 갱신하고, 가까이 와서 F 를 누르면 테트리스 봇전으로 간다.
// shortcut: 이동은 각 클라이언트에서만 돌아서 두 사람이 보는 NPC 위치가 다르다, 맞춰야 하면 서버가 틱마다 위치를 보내게 바꾼다
[RequireComponent(typeof(NavMeshAgent))]
public class NpcBot : MonoBehaviour
{
    private const float TICK = 0.5f;
    private const float TALK_DIST = 2.5f;

    [SerializeField] private Transform player;
    [SerializeField] private TextMesh label;
    [SerializeField] private float wanderRadius = 6f;
    [SerializeField] private float idleSec = 1.5f;
    [SerializeField] private string tetrisSceneName = "Tetris";

    private NavMeshAgent agent;
    private Vector3 home;
    private float nextTick, idleUntil;
    private bool near;

    private void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        home = transform.position;
    }

    private void Update()
    {
        if (Time.time >= nextTick)
        {
            nextTick = Time.time + TICK;
            Tick();
        }

        if (label != null)
        {
            label.text = near ? "CPU 봇\n[F] 봇전 하기" : "CPU 봇";
        }

        Keyboard kb = Keyboard.current;
        if (near && kb != null && kb.fKey.wasPressedThisFrame && !ChatUI.IsTyping && !RoomState.IsPlaying && RoomState.CountdownEndTime < 0f)
        {
            TetrisGame.BotMatch = true;
            SceneManager.LoadScene(tetrisSceneName);
        }
    }

    // 플레이어가 가까우면 멈춰서 바라보고, 아니면 목표에 닿았을 때 잠깐 쉬었다가 집 근처 새 지점으로 간다
    private void Tick()
    {
        near = player != null && (player.position - transform.position).sqrMagnitude < TALK_DIST * TALK_DIST;
        if (!agent.isOnNavMesh)
        {
            return;
        }
        if (near)
        {
            agent.isStopped = true;
            Vector3 dir = player.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(dir);
            return;
        }

        agent.isStopped = false;
        if (agent.pathPending || agent.remainingDistance > agent.stoppingDistance + 0.1f)
        {
            return;
        }
        if (idleUntil == 0f)
        {
            idleUntil = Time.time + idleSec;
            return;
        }
        if (Time.time < idleUntil)
        {
            return;
        }
        idleUntil = 0f;
        Vector2 r = Random.insideUnitCircle * wanderRadius;
        if (NavMesh.SamplePosition(home + new Vector3(r.x, 0f, r.y), out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            agent.SetDestination(hit.position);
        }
    }
}
