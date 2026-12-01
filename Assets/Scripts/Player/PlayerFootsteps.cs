using FMOD.Studio;
using FMODUnity;
using UnityEngine;

public class PlayerFootsteps : MonoBehaviour
{
    [SerializeField] private string defaultSurface = "Concrete"; // if no surface is detected, instead of null and silence, default to the concrete sfx

    private const string SurfaceParameter = "Surfaces"; 

    private Rigidbody rb;
    private EventInstance footsteps;
    private Collider lastGround; // floor we looked up last step
    private string currentSurface; // label the instance is set to right now

    private void Awake()
    {
        rb = GetComponent<Rigidbody>();
    }

    private void Start()
    {
        footsteps = RuntimeManager.CreateInstance(FMODEvents.instance.playerFootsteps);
    }

    public void Step(bool grounded, Collider ground)
    {
        if (!footsteps.isValid()) return; // start hasnt run yet

        Vector3 v = rb.linearVelocity;
        bool isMoving = new Vector2(v.x, v.z).sqrMagnitude > 0.01f;

        if (isMoving && grounded)
        {
            SetSurface(ground);
            footsteps.set3DAttributes(RuntimeUtils.To3DAttributes(gameObject, rb));
            footsteps.getPlaybackState(out PLAYBACK_STATE state);
            if (state == PLAYBACK_STATE.STOPPED) footsteps.start();
        }
        else
        {
            Stop();
        }
    }

    public void Stop() => footsteps.stop(STOP_MODE.ALLOWFADEOUT);

    private void SetSurface(Collider ground)
    {
        if (ground == lastGround) return;
        lastGround = ground;

        SurfaceType surface = ground != null ? ground.GetComponentInParent<SurfaceType>() : null;
        string label = surface != null ? surface.surfaceLabels : defaultSurface;
        if (label == currentSurface) return;

        currentSurface = label;
        FMOD.RESULT result = footsteps.setParameterByNameWithLabel(SurfaceParameter, label);
        if (result != FMOD.RESULT.OK)
            Debug.LogWarning($"Footsteps: couldn't set Surface to '{label}' ({result}). Check the label spelling in FMOD Studio", this);
    }

    
    private void OnDestroy() // the player is destroyed on every death reload, so the instance goes with it
    {
        footsteps.stop(STOP_MODE.IMMEDIATE);
        footsteps.release();
    }
}
