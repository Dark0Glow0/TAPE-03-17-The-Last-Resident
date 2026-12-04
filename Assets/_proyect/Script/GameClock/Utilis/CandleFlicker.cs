using UnityEngine;

namespace Tape0317.Utils
{
    /// <summary>
    /// Luz de VELA / FUEGO: tiembla suave y constante (no se apaga como una ampolleta que falla).
    /// Ponlo en una Point Light (ej. las velas del círculo ritual).
    ///
    /// Usa "ruido Perlin": un azar SUAVE (los valores cambian de a poco), que es como
    /// se mueve una llama de verdad. Random.value daría saltos bruscos, como una ampolleta mala.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public class CandleFlicker : MonoBehaviour
    {
        [Tooltip("Cuánto varía el brillo (0.3 = ±30%).")]
        [SerializeField, Range(0f, 1f)] float amount = 0.3f;
        [Tooltip("Qué tan rápido tiembla. Vela: 3-6. Fogata: 8-12.")]
        [SerializeField, Min(0.1f)] float speed = 4f;
        [Tooltip("La llama también se mueve un poquito (m). 0 = quieta.")]
        [SerializeField, Min(0f)] float wobble = 0.02f;

        Light lamp;
        float baseIntensity;
        Vector3 basePos;
        float seed;   // cada vela con su propio ritmo

        void Awake()
        {
            lamp = GetComponent<Light>();
            baseIntensity = lamp.intensity;
            basePos = transform.localPosition;
            seed = Random.Range(0f, 100f);
        }

        void Update()
        {
            float t = Time.time * speed + seed;

            // Dos ruidos mezclados: uno lento (respira) y uno rápido (chisporrotea).
            float n = Mathf.PerlinNoise(t, 0f) * 0.7f + Mathf.PerlinNoise(t * 2.7f, 5f) * 0.3f;   // 0..1
            lamp.intensity = baseIntensity * (1f + (n - 0.5f) * 2f * amount);

            if (wobble > 0f)
            {
                transform.localPosition = basePos + new Vector3(
                    Mathf.PerlinNoise(t * 0.8f, 10f) - 0.5f,
                    Mathf.PerlinNoise(t * 0.8f, 20f) - 0.5f,
                    Mathf.PerlinNoise(t * 0.8f, 30f) - 0.5f) * (wobble * 2f);
            }
        }
    }
}
