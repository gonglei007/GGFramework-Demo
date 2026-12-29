using UnityEngine;

namespace GGFramework.Demo
{
    // A scene instance borrows all of its assets from the committed stage.
    public sealed class RoomPanel : MonoBehaviour
    {
        [System.Serializable]
        internal sealed class Details
        {
            public string title = "";
            public string objective = "";
        }

        internal Details Data { get; private set; }
        internal Texture2D Emblem { get; private set; }
        internal Texture2D Star { get; private set; }
        internal AudioClip Cue { get; private set; }

        internal void Bind(Details data, Texture2D emblem, Texture2D star, AudioClip cue)
        {
            Data = data;
            Emblem = emblem;
            Star = star;
            Cue = cue;
            if (cue) gameObject.AddComponent<AudioSource>().clip = cue;
        }

        internal void Draw(GUIStyle text)
        {
            GUILayout.BeginHorizontal(GUI.skin.box);
            GUILayout.Label(Emblem, GUILayout.Width(44), GUILayout.Height(44));
            GUILayout.Label(Data.title + "  ·  " + Data.objective, text);
            if (Star)
            {
                Color previous = GUI.color;
                GUI.color = new Color(1, 1, 1, .7f + .3f * Mathf.Sin(Time.unscaledTime * 4));
                GUILayout.Label(Star, GUILayout.Width(32), GUILayout.Height(32));
                GUI.color = previous;
            }
            GUILayout.EndHorizontal();
        }
    }
}
