using UnityEngine;
using FMODUnity;
using FMOD.Studio;
using System.Collections.Generic;

public class AudioManager : MonoBehaviour
{
    private readonly List<EventInstance> eventInstances = new List<EventInstance>();

    public static AudioManager instance { get; private set; }

    private EventInstance ambienceEventInstance;

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject); // the one from the first load is still alive, drop this copy
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject); // survives scene reloads
    }

    private void Start()
    {
        if (instance != this) return; // duplicate that's about to be destroyed
        InitializeAmbience(FMODEvents.instance.mezanineAmbience, transform);
    }

    public void PlayOneShot(EventReference sound, Vector3 worldpos)
    {
        RuntimeManager.PlayOneShot(sound, worldpos);
    }

    public EventInstance CreateEventInstance(EventReference eventReference)
    {
        EventInstance eventInstance = RuntimeManager.CreateInstance(eventReference);
        eventInstances.Add(eventInstance);
        return eventInstance;
    }

    private void InitializeAmbience(EventReference ambienceEventReference, Transform followTarget)
    {
        ambienceEventInstance = CreateEventInstance(ambienceEventReference);
        RuntimeManager.AttachInstanceToGameObject(ambienceEventInstance, followTarget.gameObject);
        ambienceEventInstance.start();
    }

    public void SetAmbienceParameter(string parameterName, float parameterValue)
    {
        ambienceEventInstance.setParameterByName(parameterName, parameterValue);
    }

    private void CleanUp()
    {
        foreach (EventInstance eventInstance in eventInstances)
        {
            eventInstance.stop(FMOD.Studio.STOP_MODE.IMMEDIATE);
            eventInstance.release();
        }
    }

    private void OnDestroy()
    {
        CleanUp();
    }
}