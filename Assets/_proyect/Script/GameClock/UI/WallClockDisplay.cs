using TMPro;
using Tape0317.Core;
using UnityEngine;

namespace Tape0317.UI
{
    public class WallClockDisplay : MonoBehaviour
    {
        public enum ClockFormat { Digital24, VHS }

        [SerializeField] GameClock clock;

        [Tooltip("TMP_Text sirve tanto para TextMeshPro (3D en el mundo) como para TextMeshProUGUI (Canvas).")]
        [SerializeField] TMP_Text label;

        [SerializeField] ClockFormat format = ClockFormat.Digital24;

        [Header("En la cinta (pasado)")]
        [Tooltip("Si está vacío lo busca solo. Mientras estás DENTRO de la cinta, el reloj muestra la hora de la cinta " +
                 "(no la del presente, que queda pausada).")]
        [SerializeField] DualExperienceManager dual;
        [Tooltip("Hora en que se grabó la cinta (la misma de la cámara del pasado: 19:02).")]
        [SerializeField, Range(0, 23)] int horaCinta = 19;
        [SerializeField, Range(0, 59)] int minutoCinta = 2;

        bool enCinta;          // ¿estamos mostrando la hora de la cinta?
        float entradaCinta;    // cuándo entramos (para que avance 1 minuto por minuto real)
        int ultimoMinCinta = -1;

        void Awake()
        {
            if (dual == null) dual = FindFirstObjectByType<DualExperienceManager>();
        }

        void Update()
        {
            if (dual == null)
                return;

            // Entraste o saliste de la cinta.
            if (dual.InTape != enCinta)
            {
                enCinta = dual.InTape;
                entradaCinta = Time.time;
                ultimoMinCinta = -1;
                if (!enCinta && clock != null)
                    Show(clock.CurrentHour, clock.CurrentMinute);   // de vuelta: hora del presente
            }

            if (!enCinta)
                return;

            // En la cinta: 19:02, 19:03... (avanza con el tiempo real que llevas adentro).
            int pasados = Mathf.FloorToInt((Time.time - entradaCinta) / 60f);
            if (pasados == ultimoMinCinta)
                return;
            ultimoMinCinta = pasados;
            int total = horaCinta * 60 + minutoCinta + pasados;
            Mostrar((total / 60) % 24, total % 60);
        }

        void Reset()
        {
            label = GetComponentInChildren<TMP_Text>();
            clock = FindFirstObjectByType<GameClock>();
        }

        void OnEnable()
        {

            if (clock == null)
                return;

            clock.OnMinuteChanged += Show;

            Show(clock.CurrentHour, clock.CurrentMinute);
        }

        void OnDisable()
        {
            if (clock != null)
                clock.OnMinuteChanged -= Show;
        }

        void Start()
        {
            if (clock != null)
                Show(clock.CurrentHour, clock.CurrentMinute);
        }

        // Lo llama el reloj del presente cada minuto. En la cinta se ignora (manda la hora de la cinta).
        void Show(int hour, int minute)
        {
            if (enCinta)
                return;
            Mostrar(hour, minute);
        }

        void Mostrar(int hour, int minute)
        {
            if (label == null)
                return;

            if (format == ClockFormat.VHS)
            {
                string ampm = hour < 12 ? "AM" : "PM";
                int h12 = hour % 12 == 0 ? 12 : hour % 12;
                label.text = $"{ampm} {h12}:{minute:00}";
            }
            else
            {
                label.text = $"{hour:00}:{minute:00}";
            }
        }
    }
}
