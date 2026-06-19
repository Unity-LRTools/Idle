using UnityEngine;

namespace LRT.Smith.Idle
{
    /// <summary>
    /// MonoBehaviour de base pour recevoir les événements idle.
    /// S'enregistre et se désenregistre automatiquement auprès de <see cref="Idle"/>.
    /// </summary>
    public abstract class BaseIdleReceiver : MonoBehaviour, IIdleReceiver
    {
        protected virtual void OnEnable()
        {
            Idle.Register(this);
        }

        protected virtual void OnDisable()
        {
            Idle.Unregister(this);
        }

        /// <inheritdoc />
        public abstract void OnIdleReceive(string key,IdleEvent idleEvent);
    }
}