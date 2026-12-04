using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Tape0317.Core
{
    /// <summary>
    /// SISTEMA DE LUCES DE LA CASA.
    /// Junta todas las luces de la casa en un solo lugar para poder:
    ///  - Hacerlas PARPADEAR, cada una a su propio ritmo (no todas iguales a la vez).
    ///  - Apagarlas todas (apagón) o devolverlas a como estaban.
    ///
    /// Uso:
    ///  1. Crea un objeto vacío "Luces_Casa" y pon TODAS las luces de la casa como hijas
    ///     (living, cocina, pasillo, ático...). Este script las encuentra solo.
    ///  2. Ponle este componente a "Luces_Casa".
    ///  3. Llámalo desde donde quieras:
    ///       - MimicAttackSequence → campo "Light System" (parpadeo + apagón del ataque).
    ///       - NightDirector → On Revelation → HouseLights.Flicker (float) → ej. 3.
    ///       - Cualquier UnityEvent / PlayerTrigger → Flicker(), Blackout(), RestoreAll().
    ///
    /// Para agregar una luz nueva: basta con ponerla dentro de "Luces_Casa". Nada más.
    ///
    /// Usa la INTENSIDAD (no apaga el componente), así no pelea con DayNightCycle,
    /// que prende/apaga las lámparas a las 19:00.
    /// </summary>
    public class HouseLights : MonoBehaviour
    {
        [Header("Luces")]
        [Tooltip("Objeto que contiene las luces como hijas. Vacío = este mismo objeto.")]
        [SerializeField] Transform lightsRoot;
        [Tooltip("Luces extra que estén fuera de la carpeta (opcional).")]
        [SerializeField] List<Light> extraLights = new List<Light>();

        [Header("Parpadeo")]
        [Tooltip("Duración cuando se llama Flicker() sin número.")]
        [SerializeField, Min(0.1f)] float defaultFlickerSeconds = 3f;
        [Tooltip("Probabilidad (0-1) de que cada luz esté encendida en cada instante. Más bajo = más oscuro.")]
        [SerializeField, Range(0f, 1f)] float onChance = 0.6f;
        [Tooltip("Cuánto dura cada 'estado' de una luz (mín / máx segundos). Cada luz elige el suyo al azar.")]
        [SerializeField] Vector2 stepRange = new Vector2(0.03f, 0.2f);
        [Tooltip("Si está activo, el parpadeo EMPEORA con el tiempo (las luces se van muriendo).")]
        [SerializeField] bool getsWorse = true;
        [Tooltip("Retraso máximo al azar antes de que cada luz empiece a fallar (no fallan todas a la vez).")]
        [SerializeField, Min(0f)] float maxStartDelay = 0.5f;
        [Tooltip("Variación de brillo cuando la luz está 'encendida' durante el parpadeo (1 = siempre igual).")]
        [SerializeField, Range(0.1f, 1f)] float minBrightness = 0.5f;

        [Header("Sonido (opcional)")]
        [Tooltip("Chispazos / zumbidos eléctricos. Suenan en la posición de la luz, de vez en cuando.")]
        [SerializeField] AudioClip[] sparkClips;
        [SerializeField, Range(0f, 1f)] float sparkChance = 0.08f;
        [SerializeField, Range(0f, 1f)] float sparkVolume = 0.6f;

        readonly List<Light> lights = new List<Light>();
        readonly List<float> original = new List<float>();
        readonly List<Coroutine> running = new List<Coroutine>();

        public bool IsFlickering { get; private set; }
        public IReadOnlyList<Light> Lights => lights;

        void Awake() => Collect();

        /// <summary>
        /// Busca las luces y guarda su intensidad original. Se llama solo al empezar;
        /// llámalo de nuevo si agregas luces durante el juego.
        /// </summary>
        public void Collect()
        {
            StopAllFlicker();
            lights.Clear();
            original.Clear();

            Transform root = lightsRoot != null ? lightsRoot : transform;
            foreach (Light l in root.GetComponentsInChildren<Light>(true))
                Add(l);
            foreach (Light l in extraLights)
                Add(l);
        }

        void Add(Light l)
        {
            // Ignoramos el sol (direccional) por si alguien lo deja dentro sin querer.
            if (l == null || lights.Contains(l) || l.type == LightType.Directional)
                return;
            lights.Add(l);
            original.Add(l.intensity);
        }

        // ---------- API pública (para UnityEvents y otros scripts) ----------

        /// <summary>Parpadeo con la duración por defecto. Al final vuelven a la normalidad.</summary>
        public void Flicker() => StartFlicker(defaultFlickerSeconds, endOff: false);

        /// <summary>Parpadeo de X segundos. Al final vuelven a la normalidad.</summary>
        public void Flicker(float seconds) => StartFlicker(seconds, endOff: false);

        /// <summary>Parpadeo de X segundos y al final se APAGAN todas (antes del ataque).</summary>
        public void FlickerThenBlackout(float seconds) => StartFlicker(seconds, endOff: true);

        /// <summary>Apagón: todas a 0 de inmediato.</summary>
        public void Blackout()
        {
            StopAllFlicker();
            for (int i = 0; i < lights.Count; i++)
                if (lights[i] != null) lights[i].intensity = 0f;
        }

        /// <summary>Todas vuelven a su intensidad original.</summary>
        public void RestoreAll()
        {
            StopAllFlicker();
            for (int i = 0; i < lights.Count; i++)
                if (lights[i] != null) lights[i].intensity = original[i];
        }

        // ---------- Parpadeo ----------

        void StartFlicker(float seconds, bool endOff)
        {
            StopAllFlicker();
            IsFlickering = true;

            // Una corrutina POR LUZ: así cada una falla a su propio ritmo (random de verdad).
            for (int i = 0; i < lights.Count; i++)
                if (lights[i] != null)
                    running.Add(StartCoroutine(FlickerOne(i, seconds, endOff)));

            StartCoroutine(MarkDoneAfter(seconds + maxStartDelay));
        }

        IEnumerator FlickerOne(int i, float seconds, bool endOff)
        {
            Light l = lights[i];
            float baseIntensity = original[i];

            // No empiezan todas a la vez.
            float delay = Random.Range(0f, maxStartDelay);
            if (delay > 0f)
                yield return new WaitForSeconds(delay);

            bool wasOn = true;
            float t = 0f;
            while (t < seconds)
            {
                // Si "empeora", la probabilidad de estar encendida va bajando hasta la mitad.
                float chance = getsWorse ? Mathf.Lerp(onChance, onChance * 0.5f, t / seconds) : onChance;
                bool on = Random.value < chance;

                l.intensity = on ? baseIntensity * Random.Range(minBrightness, 1.05f) : 0f;

                // Chispazo al volver a prenderse (a veces).
                if (on && !wasOn && sparkClips != null && sparkClips.Length > 0 && Random.value < sparkChance)
                {
                    AudioClip clip = sparkClips[Random.Range(0, sparkClips.Length)];
                    if (clip != null)
                        AudioSource.PlayClipAtPoint(clip, l.transform.position, sparkVolume);
                }
                wasOn = on;

                float step = Random.Range(stepRange.x, stepRange.y);
                yield return new WaitForSeconds(step);
                t += step;
            }

            l.intensity = endOff ? 0f : baseIntensity;
        }

        IEnumerator MarkDoneAfter(float seconds)
        {
            yield return new WaitForSeconds(seconds);
            IsFlickering = false;
        }

        void StopAllFlicker()
        {
            StopAllCoroutines();
            running.Clear();
            IsFlickering = false;
        }

        // ---------- Depuración ----------

        [ContextMenu("Debug/Parpadeo 3 s")]
        void DebugFlicker() => Flicker(3f);

        [ContextMenu("Debug/Parpadeo y apagón")]
        void DebugFlickerBlackout() => FlickerThenBlackout(3f);

        [ContextMenu("Debug/Apagón")]
        void DebugBlackout() => Blackout();

        [ContextMenu("Debug/Restaurar")]
        void DebugRestore() => RestoreAll();
    }
}
