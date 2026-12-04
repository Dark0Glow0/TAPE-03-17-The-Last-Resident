using Tape0317.Core;
using Tape0317.Tape;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Locomotion;

namespace Tape0317.Core
{
    /// <summary>
    /// Limpia todo cuando llegan las 03:17 y cuando el Mimic te atrapa:
    ///  - A las 03:17 (ataque o revelación): se callan los pasos del ático para siempre
    ///    (antes seguían sonando aunque el Mimic ya te hubiera atrapado).
    ///  - Al morir (el Mimic te atrapó): se bloquea TODO el movimiento del jugador:
    ///    joystick (move/turn/teleport de XRI) y las teclas de prueba del editor (DesktopDebugMove).
    ///
    /// Montaje: agrégalo a cualquier objeto (ej. "System"). Busca solo el NightDirector.
    /// No toca ningún otro script.
    /// </summary>
    public class FinDeLaNoche : MonoBehaviour
    {
        [Tooltip("Si está vacío lo busca solo.")]
        [SerializeField] NightDirector director;

        [Tooltip("¿Bloquear el movimiento también durante la persecución? " +
                 "Apagado = puedes huir del Mimic (más miedo); solo se bloquea al morir.")]
        [SerializeField] bool bloquearDuranteAtaque = false;

        void Awake()
        {
            if (director == null) director = FindFirstObjectByType<NightDirector>();
        }

        void OnEnable()
        {
            if (director != null) director.OnPhaseChanged += AlCambiarFase;
        }

        void OnDisable()
        {
            if (director != null) director.OnPhaseChanged -= AlCambiarFase;
        }

        void AlCambiarFase(NightPhase fase)
        {
            // Pasada la hora maldita, los pasos del ático ya no tienen sentido.
            if (fase != NightPhase.Calm)
                CallarPasos();

            if (fase == NightPhase.Death || (bloquearDuranteAtaque && fase == NightPhase.Attack))
                BloquearMovimiento();
        }

        static void CallarPasos()
        {
            foreach (var pasos in FindObjectsByType<AtticFootsteps>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                pasos.StopFootsteps();
                // Corte total: también el crujido final, para que no suene encima del ataque.
                var src = pasos.GetComponent<AudioSource>();
                if (src != null) src.Stop();
            }
            Debug.Log("[FinDeLaNoche] 03:17 -> pasos del ático detenidos.");
        }

        static void BloquearMovimiento()
        {
            int n = 0;
            // Joystick de XRI: caminar, girar, teletransporte, etc. (todos heredan de LocomotionProvider).
            foreach (var p in FindObjectsByType<LocomotionProvider>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                p.enabled = false;
                n++;
            }
            // Teclas de prueba del editor (IJKL).
            foreach (var m in FindObjectsByType<Tape0317.Utils.DesktopDebugMove>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                m.enabled = false;
                n++;
            }
            Debug.Log($"[FinDeLaNoche] Atrapado -> movimiento bloqueado ({n} componentes).");
        }
    }
}
