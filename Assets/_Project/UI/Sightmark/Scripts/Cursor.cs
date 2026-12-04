using UnityEngine;

namespace UI.Sightmark
{
    [Icon("Assets/_Project/UI/Sightmark/Editor/icons8-select-cursor-96.png")]
    public class Cursor : MonoBehaviour
    {
        // This object is enabled only when there is no local player character.
        // PlayerCharacterInput owns cursor capture during gameplay.
        private void OnEnable()
        {
            if (UnityEngine.Cursor.lockState != CursorLockMode.Locked)
            {
                UnityEngine.Cursor.visible = true;
            }
        }
    }
}
