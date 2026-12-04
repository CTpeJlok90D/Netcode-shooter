using UnityEngine;
using UnityEngine.SceneManagement;

namespace Core.Matches
{
    internal static class SessionObjects
    {
        // Instantiate in the final scene before Awake/NGO records the object's scene.
        // Equipment and its character then share a scene before network parenting begins.
        internal static T Instantiate<T>(T prefab, Vector3 position, Quaternion rotation, Scene sessionScene) where T : Object
        {
            var previous = SceneManager.GetActiveScene();
            if (previous != sessionScene) SceneManager.SetActiveScene(sessionScene);
            try { return Object.Instantiate(prefab, position, rotation); }
            finally
            {
                if (previous != sessionScene && previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
            }
        }
    }
}
