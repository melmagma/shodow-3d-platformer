using System.Collections.Generic;
using UnityEngine;

public class NPCRouting : MonoBehaviour
{
    public enum LoopMode
    {
        Loop,       // 0 -> 1 -> 2 -> 0 -> 1 ...
        PingPong,   // 0 -> 1 -> 2 -> 1 -> 0 ...
        Once        // 0 -> 1 -> 2 -> stop
    }

    [System.Serializable]
    public class Waypoint
    {
        public Transform point;
        [Min(0f)] public float waitTime = 1f;
        [Tooltip("Rotate to match this waypoint's facing (yaw) while waiting.")]
        public bool useFacing;
    }

    [SerializeField] private LoopMode loopMode = LoopMode.Loop;
    [SerializeField] private List<Waypoint> waypoints = new List<Waypoint>();

    [Header("Gizmos")]
    [SerializeField] private Color gizmoColor = Color.cyan;

    public int Count => waypoints.Count;
    public LoopMode Mode => loopMode;

    public Waypoint GetWaypoint(int index) => waypoints[index];

    public Vector3 GetPosition(int index)
    {
        Transform p = waypoints[index].point;
        // A missing transform falls back to the route's own position instead of throwing.
        return p != null ? p.position : transform.position;
    }

    /// <summary>Index of the waypoint closest to a position. Used so an NPC joins the route sensibly.</summary>
    public int GetNearestIndex(Vector3 from)
    {
        int best = 0;
        float bestSqr = float.MaxValue;
        for (int i = 0; i < waypoints.Count; i++)
        {
            float sqr = (GetPosition(i) - from).sqrMagnitude;
            if (sqr < bestSqr)
            {
                bestSqr = sqr;
                best = i;
            }
        }
        return best;
    }

    /// <summary>
    /// Moves the caller's index/direction to the next waypoint.
    /// Returns false when the route is finished (only possible in Once mode).
    /// The caller owns the progress state, so this class stays stateless.
    /// </summary>
    public bool TryAdvance(ref int index, ref int direction)
    {
        int count = waypoints.Count;
        if (count == 0) return false;

        int next = index + direction;

        switch (loopMode)
        {
            case LoopMode.Loop:
                index = ((next % count) + count) % count; // safe wrap, even for negative values
                return true;

            case LoopMode.PingPong:
                if (next >= count || next < 0)
                {
                    direction = -direction;
                    next = index + direction;
                }
                index = Mathf.Clamp(next, 0, count - 1);
                return true;

            case LoopMode.Once:
                if (next >= count || next < 0) return false;
                index = next;
                return true;
        }

        return false;
    }

    [ContextMenu("Fill From Children")]
    private void FillFromChildren()
    {
#if UNITY_EDITOR
        UnityEditor.Undo.RecordObject(this, "Fill Waypoints From Children");
#endif
        waypoints.Clear();
        foreach (Transform child in transform)
            waypoints.Add(new Waypoint { point = child });
    }

    private void OnDrawGizmos()
    {
        if (waypoints == null || waypoints.Count == 0) return;

        Gizmos.color = gizmoColor;

        for (int i = 0; i < waypoints.Count; i++)
        {
            Vector3 p = GetPosition(i);
            Gizmos.DrawSphere(p, 0.25f);

#if UNITY_EDITOR
            UnityEditor.Handles.Label(p + Vector3.up * 0.6f, $"{i} ({waypoints[i].waitTime:0.#}s)");
#endif

            int next = i + 1;
            if (next >= waypoints.Count)
            {
                if (loopMode != LoopMode.Loop) break; // only Loop closes the circuit visually
                next = 0;
            }
            Gizmos.DrawLine(p, GetPosition(next));
        }
    }
}
