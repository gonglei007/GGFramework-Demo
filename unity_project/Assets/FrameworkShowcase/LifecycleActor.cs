#if UNITY_STANDALONE_WIN && !UNITY_EDITOR
using System;
using UnityEngine;

namespace GGFramework.Demo
{
    // Transient presentation. The scene host retains only the serialized checkpoint.
    public sealed class LifecycleActor : MonoBehaviour
    {
        [Serializable]
        public sealed class State
        {
            public int x, hp;
        }

        public Action<char> Record;
        public LifecyclePlayer Host;
        public int Generation { get; private set; }
        public int Health { get; private set; }
        public int X => Mathf.RoundToInt(transform.position.x);
        public int Hits { get; private set; }

        void Awake() => Record('A');
        void Start() => Record('S');

        public void Rent(State value)
        {
            Generation++;
            transform.position = new Vector3(value.x, 0, 0);
            Health = value.hp;
            gameObject.SetActive(true);
        }

        void OnEnable()
        {
            Host.Pulse += Receive;
            Record('E');
        }

        void Receive() => Hits++;

        public bool Move(int ticket, int distance)
        {
            if (!isActiveAndEnabled || ticket != Generation) return false;
            transform.position += Vector3.right * distance;
            Health -= distance * 5;
            return true;
        }

        void OnDisable()
        {
            Host.Pulse -= Receive;
            Hits = Health = 0;
            transform.position = Vector3.zero;
            Record('D');
        }

        void OnDestroy() => Record('X');
    }
}
#endif
