using Tape0317.Core;
using Tape0317.UI;
using TMPro;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace Tape0317.Interaction
{
    public class VHSPlayer : MonoBehaviour
    {
        [SerializeField] XRSocketInteractor tapeSlot;
        [SerializeField] DualExperienceManager experience;

        [Header("Menú en la tele")]
        [Tooltip("Canvas del menú del reproductor (sobre la pantalla de la tele). Empieza desactivado.")]
        [SerializeField] GameObject playerMenu;
        [Tooltip("Lo que se muestra cuando HAY cinta (nombre + botón REPRODUCIR).")]
        [SerializeField] GameObject tapePanel;
        [Tooltip("Lo que se muestra cuando NO hay cinta (ej. 'INSERTE UNA CINTA').")]
        [SerializeField] GameObject noTapePanel;
        [Tooltip("Opcional: texto donde se escribe el nombre de la cinta.")]
        [SerializeField] TMP_Text tapeLabel;
        [SerializeField] string tapeName = "CINTA 01";

        [Header("Estática de la tele")]
        [Tooltip("El objeto de la estática (ej. 'StaticTV'). Se ve con el reproductor APAGADO y se esconde al prenderlo. " +
                 "Si está vacío busca solo el 'StaticTV' más cercano al reproductor.")]
        [SerializeField] GameObject estaticaTV;
        [SerializeField] string nombreEstatica = "StaticTV";
        [Tooltip("Los menús del juego (inicio/final). Mientras se ven, NO hay estática. Si está vacío lo busca solo.")]
        [SerializeField] GameMenus menus;

        [Header("Sonido (opcional)")]
        [SerializeField] AudioSource sfx;
        [SerializeField] AudioClip insertClip;
        [Tooltip("El 'clac' + zumbido de la videocasetera al encenderse.")]
        [SerializeField] AudioClip powerOnClip;
        [SerializeField] AudioClip powerOffClip;
        [Tooltip("El mecanismo al empezar a reproducir.")]
        [SerializeField] AudioClip playClip;

        public bool IsOn { get; private set; }
        bool HasTape => tapeSlot != null && tapeSlot.hasSelection;

        void Reset() => experience = FindFirstObjectByType<DualExperienceManager>();

        void Awake()
        {
            if (playerMenu != null)
                playerMenu.SetActive(false);
            if (estaticaTV == null) estaticaTV = BuscarEstatica();
            if (menus == null) menus = FindFirstObjectByType<GameMenus>(FindObjectsInactive.Include);
        }

        // La estática sigue al reproductor: apagado = estática, prendido = menú del reproductor.
        // PERO si la tele muestra el menú de INICIO (PLAY) o el de FINAL, la estática no se pone (no se cruza).
        // Se revisa al final de cada frame porque el "On Press" del PushButton, después de llamar a PressPlay,
        // también hace StaticTV.SetActive(false). Antes eso dejaba la tele en blanco al apagar; ahora se corrige solo.
        void LateUpdate()
        {
            if (estaticaTV == null) return;
            bool hayMenuJuego = menus != null && menus.MostrandoMenu;
            bool quiero = !IsOn && !hayMenuJuego;
            if (estaticaTV.activeSelf != quiero)
                estaticaTV.SetActive(quiero);
        }

        // El "StaticTV" más cercano a este reproductor (por si hay otras teles con estática en la escena).
        GameObject BuscarEstatica()
        {
            GameObject mejor = null; float dist = float.MaxValue;
            foreach (var t in FindObjectsByType<Transform>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (t.name != nombreEstatica || t.gameObject.scene != gameObject.scene) continue;
                float d = (t.position - transform.position).sqrMagnitude;
                if (t.root != transform.root) d += 1e6f;   // preferir la del mismo mundo (Presente), no la tele del pasado
                if (d < dist) { dist = d; mejor = t.gameObject; }
            }
            if (mejor == null) Debug.LogWarning($"[VHSPlayer] No encontré '{nombreEstatica}': arrástralo al campo 'Estatica TV'.", this);
            return mejor;
        }

        void OnEnable()
        {
            if (tapeSlot != null)
            {
                tapeSlot.selectEntered.AddListener(OnTapeInserted);
                tapeSlot.selectExited.AddListener(OnTapeRemoved);
            }
        }

        void OnDisable()
        {
            if (tapeSlot != null)
            {
                tapeSlot.selectEntered.RemoveListener(OnTapeInserted);
                tapeSlot.selectExited.RemoveListener(OnTapeRemoved);
            }
        }

        // ---------- Ranura ----------

        void OnTapeInserted(SelectEnterEventArgs args)
        {
            PlaySfx(insertClip);
            RefreshMenu(); // si estaba encendido, cambia de "INSERTE UNA CINTA" a "CINTA 01"
        }

        void OnTapeRemoved(SelectExitEventArgs args) => RefreshMenu();

        // ---------- Botón físico ----------

        public void PressPower()
        {
            IsOn = !IsOn;
            PlaySfx(IsOn ? powerOnClip : powerOffClip);
            RefreshMenu();
        }

        public void PressPlay() => PressPower();

        // ---------- Menú de la tele ----------

        
        public void PlayTape()
        {
            if (!IsOn || !HasTape)
                return;

            PlaySfx(playClip);

            IsOn = false;
            RefreshMenu();

            if (experience != null)
                experience.EnterTape();
        }

        void RefreshMenu()
        {
            if (playerMenu != null)
                playerMenu.SetActive(IsOn);

            if (!IsOn)
                return;

            if (tapePanel != null) tapePanel.SetActive(HasTape);
            if (noTapePanel != null) noTapePanel.SetActive(!HasTape);
            if (tapeLabel != null) tapeLabel.text = tapeName;
        }

        void PlaySfx(AudioClip clip)
        {
            if (sfx != null && clip != null)
                sfx.PlayOneShot(clip);
        }
    }
}
