namespace LRT.Smith.Idle
{
    /// <summary>
    /// Interface à implémenter pour recevoir les événements idle.
    /// </summary>
    public interface IIdleReceiver
    {
        /// <summary>
        /// Appelé par <see cref="Idle"/> lorsqu'un timestamp enregistré sous <paramref name="key"/> est expiré.
        /// </summary>
        /// <param name="key">La clé qui a expiré.</param>
        /// <param name="idleEvent">L'événement associé (cast vers votre type concret au besoin).</param>
        void OnIdleReceive(string key, IdleEvent idleEvent);
    }
}