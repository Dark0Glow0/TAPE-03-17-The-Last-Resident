using System.Collections;
using System.Collections.Generic;
using Tape0317.Core;
using UnityEngine;

namespace Tape0317.Enemy
{
    public class MimicAttackSequence : MonoBehaviour
    {
        [SerializeField] NightDirector director;

        [Header("Mimic")]
        [Tooltip("El modelo del Mimic (con el pivote en los pies). Empieza desactivado.")]
        [SerializeField] GameObject mimic;
        [Tooltip("Dónde aparece: la puerta de entrada, una ventana...")]
        [SerializeField] Transform entryPoint;
        [SerializeField, Min(0.1f)] float moveSpeed = 1.2f;
        [Tooltip("Distancia (m) a la que te atrapa.")]
        [SerializeField, Min(0.1f)] float catchDistance = 0.9f;
        [Tooltip("Altura de los ojos del Mimic: se usa para que su cara quede frente a la tuya.")]
        [SerializeField] float mimicEyeHeight = 1.6f;
        [Tooltip("Si el jugador huye, igual lo atrapa tras este tiempo (teletransporte final).")]
        [SerializeField, Min(1f)] float maxChaseSeconds = 20f;

        [Header("Animación (opcional)")]
        [Tooltip("Animator del modelo del Mimic (en el hijo con el FBX de Mixamo). Estado inicial: Idle.")]
        [SerializeField] Animator mimicAnimator;
        [Tooltip("Nombre EXACTO del estado de caminar en el Animator Controller.")]
        [SerializeField] string walkState = "Walk";
        [Tooltip("Nombre EXACTO del estado del grito (jumpscare). Si no existe, se queda caminando.")]
        [SerializeField] string screamState = "Scream";
        [Tooltip("Desde qué segundo del clip empieza el grito. Sirve para saltarse el comienzo lento " +
                 "y que el susto pegue de inmediato. Zombie Scream: ~0.75.")]
        [SerializeField, Min(0f)] float screamStartOffset = 0.75f;
        [Tooltip("Altura de la cara DURANTE el grito. Si la animación se agacha (Zombie Scream), " +
                 "bájala para que la cara igual quede frente a la tuya. 0 = usar Mimic Eye Height.")]
        [SerializeField, Min(0f)] float jumpscareEyeHeight = 1.15f;
        [Tooltip("Segundos que se queda QUIETO en la puerta (en Idle) antes de empezar a caminar hacia ti.")]
        [SerializeField, Min(0f)] float standAtDoorSeconds = 1f;
        [Tooltip("Segundos de mezcla entre animaciones (0 = cambio brusco).")]
        [SerializeField, Min(0f)] float crossFadeSeconds = 0.25f;

        [Header("Luces de la casa")]
        [Tooltip("Sistema de luces (Luces_Casa). Si está asignado, se usa este y se ignora la lista de abajo.")]
        [SerializeField] HouseLights lightSystem;
        [Tooltip("Solo si NO usas Light System: luces sueltas (forma antigua).")]
        [SerializeField] List<Light> houseLights = new List<Light>();
        [SerializeField, Min(0f)] float flickerSeconds = 6f;
        [SerializeField, Min(0f)] float darknessSeconds = 2.5f;

        [Header("Sonido (AudioSources 3D repartidos por la casa)")]
        [Tooltip("Fuentes de sonido en distintos puntos de la casa. Spatial Blend = 1 (3D).")]
        [SerializeField] List<AudioSource> noiseSources = new List<AudioSource>();
        [Tooltip("Golpes, pasos, susurros, voces...")]
        [SerializeField] List<AudioClip> noiseClips = new List<AudioClip>();
        [Tooltip("AudioSource en el propio Mimic (3D, en loop): respiración, murmullo...")]
        [SerializeField] AudioSource mimicLoop;
        [SerializeField] AudioClip entryClip;
        [SerializeField] AudioClip screamClip;
        [SerializeField, Min(0.1f)] float jumpscareSeconds = 0.8f;

        Transform playerHead;
        bool running;

        void Reset() => director = FindFirstObjectByType<NightDirector>();

        void Awake()
        {
            if (mimic != null)
                mimic.SetActive(false);
        }

        void OnEnable()
        {
            if (director != null)
                director.OnPhaseChanged += HandlePhaseChanged;
        }

        void OnDisable()
        {
            if (director != null)
                director.OnPhaseChanged -= HandlePhaseChanged;
        }

        void HandlePhaseChanged(NightPhase phase)
        {
            if (phase == NightPhase.Attack && !running)
                StartCoroutine(RunAttack());
        }

        IEnumerator RunAttack()
        {
            running = true;

            playerHead = Camera.main != null ? Camera.main.transform : null;

            // ---- 1. Parpadeo de luces + ruidos ----
            // Con el sistema de luces: cada luz parpadea a su ritmo y al final se apagan todas.
            if (lightSystem != null)
                lightSystem.FlickerThenBlackout(flickerSeconds);

            float t = 0f;
            float nextNoise = 0f;
            while (t < flickerSeconds)
            {
                if (lightSystem == null)
                    foreach (Light l in houseLights)
                        if (l != null) l.enabled = Random.value > 0.35f;

                if (t >= nextNoise)
                {
                    PlayRandomNoise();
                    nextNoise = t + Random.Range(0.6f, 1.5f);
                }

                float step = Random.Range(0.05f, 0.2f);
                yield return new WaitForSeconds(step);
                t += step;
            }

            // ---- 2. Apagón y silencio ----
            if (lightSystem != null)
                lightSystem.Blackout();
            else
                SetLights(false);
            yield return new WaitForSeconds(darknessSeconds);

            // Si falta algo en el Inspector, al menos el juego termina en vez de quedarse colgado.
            if (mimic == null || playerHead == null)
            {
                Debug.LogWarning("[MimicAttackSequence] Falta el Mimic o la cámara: se salta al final.");
                director.KillPlayer();
                running = false;
                yield break;
            }

            // ---- 3. El Mimic aparece en la entrada ----
            if (entryPoint != null)
                mimic.transform.SetPositionAndRotation(entryPoint.position, entryPoint.rotation);
            mimic.SetActive(true);

            if (entryClip != null)
                AudioSource.PlayClipAtPoint(entryClip, mimic.transform.position);
            if (mimicLoop != null)
            {
                mimicLoop.loop = true;
                mimicLoop.Play();
            }

            // Se queda quieto en la puerta un momento (Idle): da más miedo que si arranca de inmediato.
            // Altura del suelo: la del punto donde aparece. Durante la persecución los pies
            // se quedan SIEMPRE a esta altura (antes bajaba/subía según la altura de tu cabeza
            // y por eso se hundía en el suelo).
            float groundY = mimic.transform.position.y;

            // Que te mire desde la puerta mientras está quieto.
            FacePlayer();

            if (standAtDoorSeconds > 0f)
                yield return new WaitForSeconds(standAtDoorSeconds);

            // ---- 4. Avanza hacia el jugador ----
            PlayAnimation(walkState, crossFadeSeconds);

            float chase = 0f;
            while (chase < maxChaseSeconds)
            {
                // Solo nos movemos en el plano del suelo (X/Z): la altura queda fija en groundY.
                Vector3 flat = playerHead.position - mimic.transform.position;
                flat.y = 0f;

                if (flat.magnitude <= catchDistance)
                    break;

                Vector3 pos = mimic.transform.position + flat.normalized * (moveSpeed * Time.deltaTime);
                pos.y = groundY;
                mimic.transform.position = pos;

                // Que mire al jugador, sin inclinarse hacia arriba o abajo.
                FacePlayer();

                chase += Time.deltaTime;
                yield return null;
            }

            // ---- 5. Susto: frente a la cara del jugador ----
            Vector3 forward = playerHead.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.001f)
                forward = Vector3.forward;
            forward.Normalize();

            float eye = jumpscareEyeHeight > 0f ? jumpscareEyeHeight : mimicEyeHeight;
            mimic.transform.position = playerHead.position + forward * 0.6f + Vector3.down * eye;
            mimic.transform.rotation = Quaternion.LookRotation(-forward, Vector3.up);

            // Cambio brusco (casi sin mezcla): el grito tiene que "saltar" encima del jugador.
            PlayAnimation(screamState, 0.05f, screamStartOffset);

            if (screamClip != null)
                AudioSource.PlayClipAtPoint(screamClip, playerHead.position);

            yield return new WaitForSeconds(jumpscareSeconds);

            if (mimicLoop != null)
                mimicLoop.Stop();

            director.KillPlayer();
            running = false;
        }

        /// <summary>Gira al Mimic (solo en Y) para que quede de frente al jugador.</summary>
        void FacePlayer()
        {
            if (mimic == null || playerHead == null)
                return;

            Vector3 flat = playerHead.position - mimic.transform.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.001f)
                mimic.transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
        }

        /// <summary>
        /// Cambia a un estado del Animator mezclando 'fade' segundos.
        /// Si no hay Animator o el estado no existe (ej. aún no agregas el Scream), no hace nada:
        /// así el ataque nunca se rompe por una animación que falta.
        /// </summary>
        void PlayAnimation(string state, float fade, float startAt = 0f)
        {
            if (mimicAnimator == null || string.IsNullOrEmpty(state))
                return;

            int hash = Animator.StringToHash(state);
            if (!mimicAnimator.HasState(0, hash))
            {
                Debug.LogWarning($"[MimicAttackSequence] El Animator no tiene un estado llamado '{state}'.");
                return;
            }

            // startAt: segundo del clip desde el que parte (0 = desde el comienzo).
            mimicAnimator.CrossFadeInFixedTime(hash, fade, 0, startAt);
        }

        void PlayRandomNoise()
        {
            if (noiseSources.Count == 0 || noiseClips.Count == 0)
                return;

            AudioSource source = noiseSources[Random.Range(0, noiseSources.Count)];
            AudioClip clip = noiseClips[Random.Range(0, noiseClips.Count)];
            if (source != null && clip != null)
                source.PlayOneShot(clip);
        }

        void SetLights(bool on)
        {
            foreach (Light l in houseLights)
                if (l != null) l.enabled = on;
        }

        // ---------- Depuración ----------

        [ContextMenu("Debug/Lanzar ataque ahora")]
        void DebugRunAttack()
        {
            if (!running)
                StartCoroutine(RunAttack());
        }
    }
}
