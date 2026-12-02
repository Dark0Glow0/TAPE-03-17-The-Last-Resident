using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Tape0317.Utils
{
    /// <summary>
    /// HERRAMIENTA DE EDITOR: pone objetos EN FILA a lo largo de un camino (o en CÍRCULO).
    ///
    /// Modo camino (⋮ → "Generar en el camino"):
    ///   Recorre los Path Points y pone piezas cada cierta distancia. La separación puede ir
    ///   creciendo y las piezas pueden ir "faltando" hacia el final: el sendero de piedras que
    ///   se pierde en el bosque. Sirve también para velas, troncos o piedras en los bordes.
    ///
    /// Modo círculo (⋮ → "Generar en círculo"):
    ///   Reparte piezas alrededor de un centro (ej. piedras alrededor del círculo ritual).
    ///
    /// "Generar" borra lo anterior de ESE modo y vuelve a crear. Ctrl+Z funciona.
    /// </summary>
    public class PathPlacer : MonoBehaviour
    {
        [Header("Qué poner")]
        [SerializeField] List<GameObject> prefabs = new List<GameObject>();

        [Header("Camino (coordenadas del MUNDO, en orden)")]
        [SerializeField] List<Vector3> pathPoints = new List<Vector3>
        {
            new Vector3(0f, 0f, 5f), new Vector3(-3f, 0f, 0f), new Vector3(-5f, 0f, -8f),
            new Vector3(0f, 0f, -13f), new Vector3(3.5f, 0f, -20f)
        };
        [Tooltip("Desde qué parte del camino empieza (0 = inicio, 1 = final).")]
        [SerializeField, Range(0f, 1f)] float startAt = 0f;
        [Tooltip("Hasta qué parte del camino llega. Ej. 0.5 = solo la primera mitad.")]
        [SerializeField, Range(0f, 1f)] float endAt = 0.6f;
        [Tooltip("Separación (m) entre piezas al COMIENZO del tramo.")]
        [SerializeField, Min(0.1f)] float spacingStart = 0.7f;
        [Tooltip("Separación (m) al FINAL del tramo. Más grande = las piezas se van separando.")]
        [SerializeField, Min(0.1f)] float spacingEnd = 1.8f;
        [Tooltip("0-1: probabilidad de que FALTE una pieza al final del tramo (al comienzo nunca falta).")]
        [SerializeField, Range(0f, 1f)] float missingAtEnd = 0.5f;
        [Tooltip("0 = en el centro del camino. Mayor que 0 = en los BORDES, a esa distancia (m), alternando lados.")]
        [SerializeField, Min(0f)] float sideOffset = 0f;
        [Tooltip("Desorden lateral al azar (m).")]
        [SerializeField, Min(0f)] float lateralJitter = 0.2f;

        [Header("Círculo")]
        [SerializeField] Vector3 ringCenter = new Vector3(3.5f, 0f, -22f);
        [SerializeField, Min(0.1f)] float ringRadius = 2.5f;
        [SerializeField, Min(1)] int ringCount = 9;

        [Header("Variación")]
        [SerializeField] Vector2 scaleRange = new Vector2(0.8f, 1.2f);
        [Tooltip("Giro al azar en Y (grados). 360 = cualquier dirección.")]
        [SerializeField, Range(0f, 360f)] float randomYaw = 360f;
        [SerializeField] int seed = 1998;

        [Header("Suelo")]
        [SerializeField] LayerMask groundMask = 1;
        [Tooltip("Cuánto se hunde cada pieza en el suelo (m), para que no se vea flotando.")]
        [SerializeField] float sink = 0.02f;

        const string PathContainer = "Camino_Generado";
        const string RingContainer = "Circulo_Generado";

#if UNITY_EDITOR
        [ContextMenu("Generar en el camino")]
        void GeneratePath()
        {
            if (!HasPrefabs() || pathPoints.Count < 2) return;

            Transform container = NewContainer(PathContainer);
            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();

            float total = PathLength();
            float d = Mathf.Clamp01(startAt) * total;
            float dEnd = Mathf.Clamp01(Mathf.Max(startAt, endAt)) * total;
            int made = 0, side = 1;

            while (d <= dEnd)
            {
                float t = Mathf.InverseLerp(startAt * total, dEnd, d); // 0 al comienzo del tramo, 1 al final

                // Hacia el final, algunas piezas "faltan": el sendero se pierde.
                if (R() >= missingAtEnd * t)
                {
                    PointAt(d, out Vector3 pos, out Vector3 dir);
                    Vector3 right = Vector3.Cross(Vector3.up, dir).normalized;

                    float lateral = (R() * 2f - 1f) * lateralJitter;
                    if (sideOffset > 0f) { lateral += sideOffset * side; side = -side; }
                    pos += right * lateral;

                    Place(container, pos, Quaternion.LookRotation(dir) * Quaternion.Euler(0f, (R() * 2f - 1f) * randomYaw * 0.5f, 0f), R());
                    made++;
                }

                d += Mathf.Lerp(spacingStart, spacingEnd, t);
            }

            Debug.Log($"[PathPlacer] Camino: {made} piezas en {dEnd - startAt * total:0.#} m.");
        }

        [ContextMenu("Generar en círculo")]
        void GenerateRing()
        {
            if (!HasPrefabs()) return;

            Transform container = NewContainer(RingContainer);
            var rng = new System.Random(seed + 1);
            float R() => (float)rng.NextDouble();

            for (int i = 0; i < ringCount; i++)
            {
                float a = (i + (R() - 0.5f) * 0.3f) / ringCount * Mathf.PI * 2f;
                Vector3 pos = ringCenter + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * ringRadius;
                Vector3 toCenter = (ringCenter - pos).normalized;
                Place(container, pos, Quaternion.LookRotation(toCenter) * Quaternion.Euler(0f, (R() * 2f - 1f) * randomYaw * 0.5f, 0f), R());
            }

            Debug.Log($"[PathPlacer] Círculo: {ringCount} piezas.");
        }

        [ContextMenu("Borrar camino")]
        void ClearPath() => Remove(PathContainer);

        [ContextMenu("Borrar círculo")]
        void ClearRing() => Remove(RingContainer);

        // ---------- Utilidades de editor ----------

        bool HasPrefabs()
        {
            prefabs.RemoveAll(p => p == null);
            if (prefabs.Count > 0) return true;
            Debug.LogWarning("[PathPlacer] Agrega al menos un modelo en Prefabs.");
            return false;
        }

        Transform NewContainer(string name)
        {
            Remove(name);
            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "PathPlacer");
            go.transform.SetParent(transform, false);
            return go.transform;
        }

        void Remove(string name)
        {
            Transform old = transform.Find(name);
            if (old != null) Undo.DestroyObjectImmediate(old.gameObject);
        }

        void Place(Transform container, Vector3 pos, Quaternion rot, float random01)
        {
            pos.y = GroundHeight(pos) - sink;
            var prefab = prefabs[Mathf.Min((int)(random01 * prefabs.Count), prefabs.Count - 1)];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab, container);
            go.transform.SetPositionAndRotation(pos, rot);
            go.transform.localScale = Vector3.one * Mathf.Lerp(scaleRange.x, scaleRange.y, Mathf.Repeat(random01 * 7.31f, 1f));
            go.isStatic = true;
        }
#endif

        /// <summary>Altura del suelo en ese punto: el impacto más bajo de un rayo hacia abajo.</summary>
        float GroundHeight(Vector3 p)
        {
            RaycastHit[] hits = Physics.RaycastAll(p + Vector3.up * 50f, Vector3.down, 100f, groundMask);
            if (hits.Length == 0) return p.y;
            float lowest = float.MaxValue;
            foreach (var h in hits) lowest = Mathf.Min(lowest, h.point.y);
            return lowest;
        }

        float PathLength()
        {
            float len = 0f;
            for (int i = 0; i + 1 < pathPoints.Count; i++)
                len += Vector3.Distance(Flat(pathPoints[i]), Flat(pathPoints[i + 1]));
            return len;
        }

        /// <summary>Posición y dirección a 'distance' metros desde el inicio del camino.</summary>
        void PointAt(float distance, out Vector3 pos, out Vector3 dir)
        {
            for (int i = 0; i + 1 < pathPoints.Count; i++)
            {
                Vector3 a = Flat(pathPoints[i]), b = Flat(pathPoints[i + 1]);
                float seg = Vector3.Distance(a, b);
                if (distance <= seg || i + 2 == pathPoints.Count)
                {
                    dir = (b - a).normalized;
                    pos = Vector3.Lerp(a, b, seg > 0f ? Mathf.Clamp01(distance / seg) : 0f);
                    return;
                }
                distance -= seg;
            }
            pos = Flat(pathPoints[0]);
            dir = Vector3.forward;
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        void OnDrawGizmosSelected()
        {
            // Camino completo (gris), tramo que se va a llenar (amarillo) y el círculo (rojo).
            Gizmos.color = Color.gray;
            for (int i = 0; i + 1 < pathPoints.Count; i++)
                Gizmos.DrawLine(pathPoints[i] + Vector3.up * 0.1f, pathPoints[i + 1] + Vector3.up * 0.1f);

            if (pathPoints.Count >= 2)
            {
                float total = PathLength();
                Gizmos.color = Color.yellow;
                PointAt(startAt * total, out Vector3 s, out _);
                PointAt(Mathf.Max(startAt, endAt) * total, out Vector3 e, out _);
                Gizmos.DrawWireSphere(s + Vector3.up * 0.1f, 0.4f);
                Gizmos.DrawWireSphere(e + Vector3.up * 0.1f, 0.4f);
            }

            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            const int seg = 32;
            Vector3 prev = ringCenter + new Vector3(ringRadius, 0f, 0f);
            for (int i = 1; i <= seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                Vector3 next = ringCenter + new Vector3(Mathf.Cos(a) * ringRadius, 0f, Mathf.Sin(a) * ringRadius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
