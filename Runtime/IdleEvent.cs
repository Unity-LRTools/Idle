using System;

namespace LRT.Smith.Idle
{
    /// <summary>
    /// Classe de base pour tous les événements idle.
    /// Héritez de cette classe pour ajouter des données métier.
    /// </summary>
    [Serializable]
    public class IdleEvent
    {
        public string eventType;

        public IdleEvent()
        {
            eventType = GetType().Name;
        }
    }
}