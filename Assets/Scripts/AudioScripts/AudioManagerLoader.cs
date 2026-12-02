using UnityEngine;

public class AudioManagerLoader : MonoBehaviour
{
    public AudioManager theAM;

    private void Awake()
    {
        if (FindAnyObjectByType<AudioManager>() != null) return;

        if (theAM == null)
        {
            Debug.LogError("AudioManagerLoader: assign the AudioManager prefab to theAM", this);
            return;
        }
        Instantiate(theAM); // AudioManager's own Awake sets instance + DontDestroyOnLoad
    }
}