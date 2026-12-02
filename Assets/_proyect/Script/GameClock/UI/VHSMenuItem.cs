using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Tape0317.UI
{
    /// <summary>
    /// Opción de un menú estilo VHS (REPRODUCIR, JUGAR, SALIR...).
    ///  - Al pasar el rayo por encima: se marca (franja + color + cursor '>>' parpadeando) y suena "tic".
    ///  - Al apretar (seleccionar): suena el "clac/bip" de confirmación.
    ///
    /// IMPORTANTE (sonido): el AudioSource (Sfx) debe estar FUERA del menú (ej. en la tele o en System).
    /// Muchos botones apagan el menú al apretarlos (REPRODUCIR, JUGAR...): si el AudioSource
    /// estuviera dentro del menú, se apagaría junto con él y el sonido de selección no se oiría.
    /// </summary>
    public class VHSMenuItem : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler,
        IPointerClickHandler, ISubmitHandler
    {
        [Header("Partes")]
        [Tooltip("La franja que marca la opción elegida.")]
        [SerializeField] Graphic highlightBar;
        [SerializeField] TMP_Text label;
        [Tooltip("Opcional: lo que parpadea al lado de la opción marcada. Puede ser un Image " +
                 "(ej. el sprite '>>' del pack PSX) o un texto TMP con '>'.")]
        [SerializeField] Graphic cursor;

        [Header("Colores del texto")]
        [SerializeField] Color normalTextColor = Color.white;
        [Tooltip("Color del texto cuando está marcada (normalmente el color del fondo del menú).")]
        [SerializeField] Color highlightedTextColor = new Color32(0x0D, 0x1F, 0xB0, 0xFF);

        [Header("Cursor")]
        [SerializeField, Min(0.05f)] float cursorBlinkSeconds = 0.4f;

        [Header("Sonido (opcional)")]
        [Tooltip("AudioSource FUERA del menú (ej. en la tele). Puede ser el mismo para todos los botones.")]
        [SerializeField] AudioSource sfx;
        [Tooltip("Al pasar el rayo por encima (ej. Menu_Hover).")]
        [SerializeField] AudioClip hoverClip;
        [Tooltip("Al apretar la opción (ej. Menu_Select).")]
        [SerializeField] AudioClip selectClip;

        bool highlighted;
        float blinkTimer;
        Selectable selectable; // el Button de este objeto (para no sonar si está desactivado)

        void Reset()
        {
            label = GetComponentInChildren<TMP_Text>();
        }

        void Awake() => selectable = GetComponent<Selectable>();

        void OnEnable() => SetHighlighted(false, playSound: false);

        void OnDisable() => SetHighlighted(false, playSound: false);

        // ---------- Pasar por encima ----------
        public void OnPointerEnter(PointerEventData eventData) => SetHighlighted(true, playSound: true);
        public void OnPointerExit(PointerEventData eventData) => SetHighlighted(false, playSound: false);
        public void OnSelect(BaseEventData eventData) => SetHighlighted(true, playSound: true);
        public void OnDeselect(BaseEventData eventData) => SetHighlighted(false, playSound: false);

        // ---------- Apretar ----------
        // OnPointerClick: con el rayo del control (o el mouse en el simulador).
        // OnSubmit: si alguna vez se navega el menú con teclado/joystick.
        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                PlaySelect();
        }

        public void OnSubmit(BaseEventData eventData) => PlaySelect();

        void PlaySelect()
        {
            // Si el botón está bloqueado (Interactable apagado), no suena.
            if (selectable != null && !selectable.IsInteractable())
                return;

            Play(selectClip);
        }

        void SetHighlighted(bool on, bool playSound)
        {
            if (on && highlighted)
                return;

            highlighted = on;
            blinkTimer = 0f;

            if (highlightBar != null) highlightBar.enabled = on;
            if (label != null) label.color = on ? highlightedTextColor : normalTextColor;
            if (cursor != null) cursor.enabled = on;

            if (on && playSound)
                Play(hoverClip);
        }

        void Play(AudioClip clip)
        {
            // isActiveAndEnabled: evita el aviso "Can not play a disabled audio source"
            // si alguien dejó el AudioSource dentro del menú y este ya se apagó.
            if (sfx != null && clip != null && sfx.isActiveAndEnabled)
                sfx.PlayOneShot(clip);
        }

        void Update()
        {
            if (!highlighted || cursor == null)
                return;

            blinkTimer += Time.unscaledDeltaTime;
            if (blinkTimer >= cursorBlinkSeconds)
            {
                blinkTimer = 0f;
                cursor.enabled = !cursor.enabled;
            }
        }
    }
}
