using System.Net.NetworkInformation;
using UnityEngine;
using UnityEngine.AI;

public enum NPCState
{
    Idle,
    Patrolling,
    Roaming
}

public class NPCBase : MonoBehaviour
{
    // Within a state, the NPC is either walking somewhere or standing and waiting.
    private enum Phase { Moving, Waiting }
    private enum MoveResult { InProgress, Arrived, Failed }

    [Header("Startup")]
    [SerializeField] private NPCState startingState = NPCState.Idle;

    [Header("Patrol")]
    [SerializeField] private NPCRouting patrolRoute;
    [SerializeField, Min(0.1f)] private float patrolSpeed = 2f;

    [Header("Roam")]
    [SerializeField, Min(0.1f)] private float roamRadius = 10f;
    [Tooltip("Roam targets closer than this to the NPC are rejected, so it doesn't shuffle in place.")]
    [SerializeField, Min(0f)] private float minRoamDistance = 3f;
    [Tooltip("Random wait (min, max) in seconds after reaching a roam point.")]
    [SerializeField] private Vector2 roamWaitRange = new Vector2(2f, 5f);
    [SerializeField, Min(0.1f)] private float roamSpeed = 1.5f;
    [SerializeField, Min(1)] private int roamAttempts = 8;

    [Header("Navigation")]
    [SerializeField, Min(0f)] private float arrivalTolerance = 0.2f;
    [Tooltip("How far a target may be from the NavMesh and still get snapped onto it.")]
    [SerializeField, Min(0.1f)] private float navMeshSampleDistance = 2f;
    [SerializeField, Min(0f)] private float turnSpeed = 180f;
    [Tooltip("Seconds standing still while supposedly moving before the destination is abandoned.")]
    [SerializeField, Min(0.5f)] private float stuckTimeout = 3f;
    [Tooltip("Delay before trying again after a destination fails.")]
    [SerializeField, Min(0.1f)] private float retryDelay = 0.5f;

    public NPCState State { get; private set; } = NPCState.Idle;
    public NPCRouting Route => patrolRoute;
    public Vector3 HomePosition { get; private set; }
    protected NavMeshAgent Agent { get; private set; }

    
    private Phase phase;
    private float waitEndTime;
    private float stuckTimer;
    private int waypointIndex;
    private int direction = 1;
    private bool hasFacing;
    private Quaternion facingRotation;

    // ------------------------------------------------------------------ Unity

    protected virtual void Awake()
    {
        Agent = GetComponent<NavMeshAgent>();
        HomePosition = transform.position;
    }

    
    protected virtual void Start()
    {
        switch (startingState)
        {
            case NPCState.Patrolling: StartPatrol(patrolRoute); break;
            case NPCState.Roaming: StartRoaming(); break;
            default: GoIdle(); break;
        }
    }

    protected virtual void Update()
    {
        switch (State)
        {
            case NPCState.Patrolling: TickPatrol(); break;
            case NPCState.Roaming: TickRoam(); break;
        }
    }

    private void OnValidate()
    {
        minRoamDistance = Mathf.Min(minRoamDistance, roamRadius);
        roamWaitRange.y = Mathf.Max(roamWaitRange.x, roamWaitRange.y);
    }

    // ------------------------------------------------------------ Public API

    /// <summary>Patrol a route. startIndex -1 means "begin at the nearest waypoint".</summary>
    public void StartPatrol(NPCRouting route, int startIndex = -1)
    {
        if (route == null || route.Count == 0)
        {
            Debug.LogWarning($"{name}: StartPatrol called without a valid route.", this);
            GoIdle();
            return;
        }

        patrolRoute = route;
        waypointIndex = startIndex >= 0
            ? Mathf.Min(startIndex, route.Count - 1)
            : route.GetNearestIndex(transform.position);
        direction = 1;

        Agent.speed = patrolSpeed;
        ChangeState(NPCState.Patrolling);
        BeginMoveToWaypoint();
    }

    /// <summary>Wander randomly around HomePosition.</summary>
    public void StartRoaming()
    {
        Agent.speed = roamSpeed;
        ChangeState(NPCState.Roaming);
        BeginRoamMove();
    }

    /// <summary>Stop moving and do nothing until told otherwise.</summary>
    public void GoIdle()
    {
        if (Agent.isOnNavMesh) Agent.ResetPath();
        ChangeState(NPCState.Idle);
    }

    /// <summary>Change the point roaming is centered on (e.g. when the NPC "moves house").</summary>
    public void SetHome(Vector3 position) => HomePosition = position;

    // ------------------------------------------------------------ Overridable hooks

    protected virtual void OnStateChanged(NPCState oldState, NPCState newState) { }
    protected virtual void OnWaypointReached(int index) { }
    protected virtual void OnRouteFinished() { }
    protected virtual void OnRoamDestinationReached() { }

    // ------------------------------------------------------------ Patrol logic

    private void BeginMoveToWaypoint()
    {
        hasFacing = false;

        if (TryMoveTo(patrolRoute.GetPosition(waypointIndex)))
            phase = Phase.Moving;
        else
            BeginWait(retryDelay); // unreachable waypoint: pause briefly, then skip to the next one
    }

    private void TickPatrol()
    {
        if (phase == Phase.Moving)
        {
            switch (CheckMovement())
            {
                case MoveResult.Arrived:
                    {
                        OnWaypointReached(waypointIndex);
                        if (State != NPCState.Patrolling) return; // a hook may have changed our state

                        NPCRouting.Waypoint wp = patrolRoute.GetWaypoint(waypointIndex);
                        BeginWait(wp.waitTime);

                        if (wp.useFacing && wp.point != null)
                        {
                            hasFacing = true;
                            facingRotation = Quaternion.Euler(0f, wp.point.eulerAngles.y, 0f);
                        }
                        break;
                    }
                case MoveResult.Failed:
                    BeginWait(retryDelay);
                    break;
            }
        }
        else
        {
            if (hasFacing)
                transform.rotation = Quaternion.RotateTowards(
                    transform.rotation, facingRotation, turnSpeed * Time.deltaTime);

            if (Time.time >= waitEndTime)
                AdvanceWaypoint();
        }
    }

    private void AdvanceWaypoint()
    {
        if (patrolRoute.TryAdvance(ref waypointIndex, ref direction))
        {
            BeginMoveToWaypoint();
        }
        else
        {
            OnRouteFinished();
            if (State == NPCState.Patrolling) GoIdle();
        }
    }

    // ------------------------------------------------------------ Roam logic

    private void BeginRoamMove()
    {
        float minSqr = minRoamDistance * minRoamDistance;

        for (int i = 0; i < roamAttempts; i++)
        {
            Vector2 offset = Random.insideUnitCircle * roamRadius;
            Vector3 candidate = HomePosition + new Vector3(offset.x, 0f, offset.y);

            if ((candidate - transform.position).sqrMagnitude < minSqr) continue;

            if (TryMoveTo(candidate))
            {
                phase = Phase.Moving;
                return;
            }
        }

        BeginWait(retryDelay); // nothing valid found this time; try again shortly
    }

    private void TickRoam()
    {
        if (phase == Phase.Moving)
        {
            switch (CheckMovement())
            {
                case MoveResult.Arrived:
                    OnRoamDestinationReached();
                    if (State != NPCState.Roaming) return;
                    BeginWait(Random.Range(roamWaitRange.x, roamWaitRange.y));
                    break;

                case MoveResult.Failed:
                    BeginWait(retryDelay);
                    break;
            }
        }
        else if (Time.time >= waitEndTime)
        {
            BeginRoamMove();
        }
    }

    // ------------------------------------------------------------ Shared helpers

    /// <summary>Snaps the target onto the NavMesh and sends the agent there. Returns false on failure.</summary>
    protected bool TryMoveTo(Vector3 target)
    {
        if (!Agent.isOnNavMesh) return false;

        if (!NavMesh.SamplePosition(target, out NavMeshHit hit, navMeshSampleDistance, Agent.areaMask))
            return false;

        if (!Agent.SetDestination(hit.position)) return false;

        stuckTimer = 0f;
        return true;
    }

    private MoveResult CheckMovement()
    {
        // While a path is still being calculated, remainingDistance/pathStatus are not trustworthy.
        if (Agent.pathPending) return MoveResult.InProgress;

        if (Agent.pathStatus == NavMeshPathStatus.PathInvalid) return MoveResult.Failed;

        if (Agent.remainingDistance <= Agent.stoppingDistance + arrivalTolerance)
            return MoveResult.Arrived;

        // Not there yet. If we've barely moved for a while, something is blocking us.
        if (Agent.velocity.sqrMagnitude < 0.01f)
        {
            stuckTimer += Time.deltaTime;
            if (stuckTimer >= stuckTimeout) return MoveResult.Failed;
        }
        else
        {
            stuckTimer = 0f;
        }

        return MoveResult.InProgress;
    }

    private void BeginWait(float duration)
    {
        phase = Phase.Waiting;
        waitEndTime = Time.time + duration;
    }

    private void ChangeState(NPCState newState)
    {
        NPCState old = State;
        State = newState;
        if (old != newState) OnStateChanged(old, newState);
    }

    // ------------------------------------------------------------ Gizmos

    private void OnDrawGizmosSelected()
    {
#if UNITY_EDITOR
        Vector3 center = Application.isPlaying ? HomePosition : transform.position;
        UnityEditor.Handles.color = Color.yellow;
        UnityEditor.Handles.DrawWireDisc(center, Vector3.up, roamRadius);
#endif
    }
}
