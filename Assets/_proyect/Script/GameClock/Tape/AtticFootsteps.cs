using System.Collections;
using System.Collections.Generic;
using Tape0317.Core;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Tape0317.Tape
{
    /// <summary>
    /// Pasos en el ático (GDD: "se escucharon pasos, Héctor subió a investigar...").
    ///
    /// Cómo funciona:
    ///  1. Cuando empieza el juego (el reloj arranca al apretar JUGAR), espera unos segundos
    ///     para que el jugador alcance a explorar la casa.
    ///  2. Suenan pasos ARRIBA, por tandas, con silencios entre medio. Cada tanda suena en un
    ///     punto distinto del ático, así parece que alguien CAMINA allá arriba.
    ///  3. Se detienen solos cuando:
    ///       - el jugador toma la cinta (Tape Grab), o
    ///       - alguien llama a StopFootsteps() (ej. un PlayerTrigger en la escalera del ático:
    ///         al subir "no hay nadie").
    ///
    /// Montaje:
    ///  - Un objeto vacío "Pasos_Atico" con este componente + un AudioSource 3D
    ///    (Spatial Blend = 1, Play On Awake apagado, Max Distance ~15).
    ///  - Opcional: 2-4 objetos vacíos repartidos por el ático en "Points" (los pasos se mueven).
    ///  - Tape Grab: el XRGrabInteractable de la cinta (Cinta_01).
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class AtticFootsteps : MonoBehaviour
    {
        [Header("Cuándo empieza")]
        [Tooltip("Para saber cuándo empezó el juego (se pone en marcha al apretar JUGAR).")]
        [SerializeField] GameClock clock;
        [Tooltip("Segundos de exploración antes de los primeros pasos.")]
        [SerializeField, Min(0f)] float startDelay = 20f;
        [Tooltip("Si está apagado, NO empieza solo: hay que llamar a StartFootsteps() (ej. desde un PlayerTrigger).")]
        [SerializeField] bool startAutomatically = true;

        [Header("Sonido")]
        [SerializeField] AudioClip[] footstepClips;
        [Tooltip("Silencio entre una tanda de pasos y la siguiente (mín / máx segundos).")]
        [SerializeField] Vector2 pauseRange = new Vector2(4f, 9f);
        [Tooltip("Variación de tono al azar, para que no suene siempre igual.")]
        [SerializeField, Range(0f, 0.3f)] float pitchVariation = 0.08f;
        [Tooltip("Opcional: un crujido/golpe final cuando los pasos se detienen.")]
        [SerializeField] AudioClip stopClip;

        [Header("Dónde (opcional)")]
        [Tooltip("Puntos del ático. Cada tanda suena en el siguiente: parece que alguien camina arriba. " +
                 "Vacío = suena donde está este objeto.")]
        [SerializeField] List<Transform> points = new List<Transform>();

        [Header("Cuándo se detienen")]
        [Tooltip("La cinta: al tomarla, los pasos paran.")]
        [SerializeField] XRGrabInteractable tapeGrab;

        [Header("Eventos")]
        [SerializeField] UnityEvent onFootstepsStarted;
        [SerializeField] UnityEvent onFootstepsStopped;

        public bool IsPlaying { get; private set; }

        AudioSource source;
        Coroutine routine;
        bool finished;   // una vez que paran, no vuelven a empezar
        int pointIndex;

        void Reset()
        {
            clock = FindFirstObjectByType<GameClock>();
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1f;   // 3D: se escucha "desde arriba"
            source.maxDistance = 15f;
        }

        void Awake()
        {
            source = GetComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
        }

        void OnEnable()
        {
            if (tapeGrab != null)
                tapeGrab.selectEntered.AddListener(OnTapeGrabbed);
        }

        void OnDisable()
        {
            if (tapeGrab != null)
                tapeGrab.selectEntered.RemoveListener(OnTapeGrabbed);
        }

        void Start()
        {
            if (startAutomatically)
                StartCoroutine(WaitForGameThenStart());
        }

        IEnumerator WaitForGameThenStart()
        {
            // Esperamos a que el jugador aprete JUGAR (ahí arranca el reloj).
            if (clock != null)
                while (!clock.IsRunning)
                    yield return null;

            yield return new WaitForSeconds(startDelay);
            StartFootsteps();
        }

        void OnTapeGrabbed(SelectEnterEventArgs args) => StopFootsteps();

        // ---------- API pública (para UnityEvents / PlayerTrigger) ----------

        /// <summary>Empieza los pasos (si no habían terminado ya).</summary>
        public void StartFootsteps()
        {
            if (finished || IsPlaying || footstepClips == null || footstepClips.Length == 0)
                return;

            IsPlaying = true;
            routine = StartCoroutine(FootstepsLoop());
            onFootstepsStarted?.Invoke();
        }

        /// <summary>Detiene los pasos para siempre (ej. al tomar la cinta o al subir al ático).</summary>
        public void StopFootsteps()
        {
            finished = true;   // aunque todavía no hubieran empezado: ya no tiene sentido que suenen

            if (!IsPlaying)
                return;

            IsPlaying = false;
            if (routine != null)
                StopCoroutine(routine);

            // Un corte seco da más miedo que un fade: "alguien se quedó quieto".
            source.Stop();
            if (stopClip != null)
                source.PlayOneShot(stopClip);

            onFootstepsStopped?.Invoke();
        }

        IEnumerator FootstepsLoop()
        {
            while (IsPlaying)
            {
                // Siguiente punto del ático (si hay).
                if (points.Count > 0)
                {
                    Transform p = points[pointIndex % points.Count];
                    if (p != null)
                        transform.position = p.position;
                    pointIndex++;
                }

                AudioClip clip = footstepClips[Random.Range(0, footstepClips.Length)];
                if (clip != null)
                {
                    source.pitch = 1f + Random.Range(-pitchVariation, pitchVariation);
                    source.clip = clip;
                    source.Play();
                    // Esperamos a que termine la tanda (ajustado por el pitch).
                    yield return new WaitForSeconds(clip.length / Mathf.Max(0.01f, source.pitch));
                }

                yield return new WaitForSeconds(Random.Range(pauseRange.x, pauseRange.y));
            }
        }

        // ---------- Depuración ----------

        [ContextMenu("Debug/Empezar pasos ahora")]
        void DebugStart() => StartFootsteps();

        [ContextMenu("Debug/Detener pasos")]
        void DebugStop() => StopFootsteps();

        void OnDrawGizmosSelected()
        {
            // Dibuja los puntos del ático para verlos en la vista Scene.
            Gizmos.color = new Color(1f, 0.6f, 0.1f);
            foreach (Transform p in points)
                if (p != null)
                    Gizmos.DrawWireSphere(p.position, 0.3f);
        }
    }
}
