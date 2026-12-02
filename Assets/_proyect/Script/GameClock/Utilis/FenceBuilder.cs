using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Tape0317.Utils
{
    public class FenceBuilder : MonoBehaviour
    {
        public enum LongAxis { X, Z }

        [SerializeField] GameObject fencePrefab;
        [Tooltip("Tamaño del rectángulo en metros (X = ancho, Y = largo en Z). Centrado en este objeto.")]
        [SerializeField] Vector2 size = new Vector2(70f, 65f);
        [Tooltip("Largo de un tramo en metros. 0 = lo mide solo a partir del modelo.")]
        [SerializeField, Min(0f)] float segmentLength = 0f;
        [Tooltip("Hacia qué eje del modelo está 'lo largo' del tramo. Si las piezas salen atravesadas, cambia a Z.")]
        [SerializeField] LongAxis modelLongAxis = LongAxis.X;
        [Tooltip("Escala extra del modelo (ej. 2 para que el tramo sea el doble de grande).")]
        [SerializeField, Min(0.01f)] float modelScale = 1f;

        [Header("Colisión")]
        [SerializeField] bool addColliders = true;
        [SerializeField, Min(0.1f)] float colliderHeight = 2f;

        const string ContainerName = "Valla_Generada";

#if UNITY_EDITOR
        [ContextMenu("Generar valla")]
        void Build()
        {
            if (fencePrefab == null)
            {
                Debug.LogWarning("[FenceBuilder] Falta asignar Fence Prefab.");
                return;
            }

            Clear();

            var container = new GameObject(ContainerName);
            Undo.RegisterCreatedObjectUndo(container, "Generar valla");
            container.transform.SetParent(transform, false);

            float len = segmentLength > 0f ? segmentLength : MeasureLength();
            if (len <= 0.01f)
            {
                Debug.LogWarning("[FenceBuilder] No pude medir el modelo. Escribe Segment Length a mano.");
                return;
            }

            float hx = size.x * 0.5f, hz = size.y * 0.5f;
            Vector3[] corners =
            {
                new Vector3(-hx, 0f, -hz), new Vector3(hx, 0f, -hz),
                new Vector3(hx, 0f, hz),   new Vector3(-hx, 0f, hz)
            };

            int pieces = 0;
            for (int side = 0; side < 4; side++)
            {
                Vector3 a = corners[side];
                Vector3 b = corners[(side + 1) % 4];
                Vector3 dir = (b - a).normalized;
                float dist = Vector3.Distance(a, b);

                int count = Mathf.Max(1, Mathf.RoundToInt(dist / len));
                float step = dist / count;
                float stretch = step / len; // estira un poco cada tramo para cerrar los huecos

                // Rotación para que el eje largo del modelo apunte a lo largo del lado.
                Quaternion rot = Quaternion.LookRotation(dir, Vector3.up);
                if (modelLongAxis == LongAxis.X)
                    rot *= Quaternion.Euler(0f, -90f, 0f);

                for (int i = 0; i < count; i++)
                {
                    Vector3 localPos = a + dir * (step * (i + 0.5f));
                    var piece = (GameObject)PrefabUtility.InstantiatePrefab(fencePrefab, container.transform);
                    piece.transform.localPosition = localPos;
                    piece.transform.localRotation = rot;

                    Vector3 s = Vector3.one * modelScale;
                    if (modelLongAxis == LongAxis.X) s.x *= stretch; else s.z *= stretch;
                    piece.transform.localScale = s;

                    piece.isStatic = true; // para que Unity los agrupe (mejor rendimiento en el Quest)
                    pieces++;
                }

                if (addColliders)
                {
                    var wall = new GameObject($"Colision_Lado{side + 1}");
                    wall.transform.SetParent(container.transform, false);
                    wall.transform.localPosition = (a + b) * 0.5f + Vector3.up * (colliderHeight * 0.5f);
                    wall.transform.localRotation = Quaternion.LookRotation(dir, Vector3.up);
                    var box = wall.AddComponent<BoxCollider>();
                    box.size = new Vector3(0.3f, colliderHeight, dist);
                    wall.isStatic = true;
                }
            }

            Debug.Log($"[FenceBuilder] Valla generada: {pieces} tramos de ~{len:0.##} m.");
        }

        [ContextMenu("Borrar valla")]
        void Clear()
        {
            Transform old = transform.Find(ContainerName);
            if (old != null)
                Undo.DestroyObjectImmediate(old.gameObject);
        }

        /// <summary>Mide el largo del modelo usando el tamaño de sus Renderers.</summary>
        float MeasureLength()
        {
            var temp = (GameObject)PrefabUtility.InstantiatePrefab(fencePrefab);
            temp.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            temp.transform.localScale = Vector3.one * modelScale;

            var renderers = temp.GetComponentsInChildren<Renderer>();
            float len = 0f;
            if (renderers.Length > 0)
            {
                Bounds b = renderers[0].bounds;
                foreach (var r in renderers) b.Encapsulate(r.bounds);
                len = modelLongAxis == LongAxis.X ? b.size.x : b.size.z;
            }

            DestroyImmediate(temp);
            return len;
        }
#endif

        void OnDrawGizmosSelected()
        {
            // Dibuja el rectángulo en la vista Scene para ver dónde quedará la valla.
            Gizmos.color = new Color(0.8f, 0.55f, 0.25f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.up * 0.5f, new Vector3(size.x, 1f, size.y));
        }
    }
}
