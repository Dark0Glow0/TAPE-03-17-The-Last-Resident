using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace Tape0317.Utils
{
    /// <summary>
    /// HERRAMIENTA DE EDITOR: reparte árboles (o rocas, arbustos...) al azar dentro de un rectángulo.
    ///  - Más denso en el BORDE (tapa la valla y el final del mapa), más ralo adentro.
    ///  - Respeta zonas prohibidas: círculos (la casa, el claro del círculo ritual) y el CAMINO.
    ///  - Tamaño y giro al azar para que se vea natural. Se apoya en el suelo con un raycast.
    ///
    /// Uso: objeto vacío en el centro de la zona → este componente → asignar modelos →
    ///      ⋮ → "Generar". Para cambiar: ajusta valores (o cambia la Seed) y "Generar" otra vez.
    /// Tip: usa UN componente para árboles y OTRO (en otro objeto) para arbustos o rocas.
    /// </summary>
    public class TreeScatter : MonoBehaviour
    {
        [System.Serializable]
        public struct NoGoCircle
        {
            public string name;
            public Vector3 center;   // en coordenadas del MUNDO
            public float radius;
        }

        [Header("Qué poner")]
        [Tooltip("Modelos a repartir. Se elige uno al azar para cada posición.")]
        [SerializeField] List<GameObject> prefabs = new List<GameObject>();

        [Header("Dónde")]
        [Tooltip("Rectángulo en metros (X = ancho, Y = largo en Z), centrado en este objeto.")]
        [SerializeField] Vector2 areaSize = new Vector2(68f, 63f);
        [Tooltip("Cuántos intenta poner en total.")]
        [SerializeField, Min(1)] int count = 220;
        [Tooltip("Ancho (m) de la franja del borde donde el bosque es denso.")]
        [SerializeField, Min(0f)] float borderBand = 9f;
        [Tooltip("0-1: qué tanto se aceptan árboles en el interior (1 = igual de denso que el borde).")]
        [SerializeField, Range(0f, 1f)] float innerDensity = 0.25f;
        [Tooltip("Distancia mínima entre dos árboles (m).")]
        [SerializeField, Min(0f)] float minSpacing = 2.2f;

        [Header("Zonas prohibidas")]
        [SerializeField] List<NoGoCircle> noGoCircles = new List<NoGoCircle>
        {
            new NoGoCircle { name = "Casa", center = new Vector3(0f, 0f, 10f), radius = 9f },
            new NoGoCircle { name = "Claro del círculo", center = new Vector3(3.5f, 0f, -22f), radius = 7f },
        };
        [Tooltip("Puntos del camino (coordenadas del MUNDO), en orden.")]
        [SerializeField] List<Vector3> pathPoints = new List<Vector3>
        {
            new Vector3(0f, 0f, 5f), new Vector3(-3f, 0f, 0f), new Vector3(-5f, 0f, -8f),
            new Vector3(0f, 0f, -13f), new Vector3(3.5f, 0f, -20f)
        };
        [Tooltip("Distancia libre a cada lado del camino (m).")]
        [SerializeField, Min(0f)] float pathClearance = 3f;

        [Header("Respetar a otros")]
        [Tooltip("Otros TreeScatter ya generados (ej. el Bosque). No se pondrá nada a menos de Avoid Distance de lo suyo.")]
        [SerializeField] List<TreeScatter> avoidOthers = new List<TreeScatter>();
        [SerializeField, Min(0f)] float avoidDistance = 1.5f;

        [Header("Variación")]
        [SerializeField] Vector2 scaleRange = new Vector2(0.8f, 1.4f);
        [Tooltip("Mismo número = mismo bosque. Cámbialo para probar otra distribución.")]
        [SerializeField] int seed = 317;

        [Header("Suelo y colisión")]
        [Tooltip("Capas contra las que se busca el suelo (normalmente Default).")]
        [SerializeField] LayerMask groundMask = 1;
        [Tooltip("Agrega un collider de tronco para no atravesar los árboles.")]
        [SerializeField] bool addTrunkCollider = true;
        [SerializeField, Min(0.05f)] float trunkRadius = 0.3f;
        [SerializeField, Min(0.5f)] float trunkHeight = 3f;

        const string ContainerName = "Generados";

#if UNITY_EDITOR
        [ContextMenu("Generar")]
        void Generate()
        {
            prefabs.RemoveAll(p => p == null);
            if (prefabs.Count == 0)
            {
                Debug.LogWarning("[TreeScatter] Agrega al menos un modelo en Prefabs.");
                return;
            }

            Clear();
            var container = new GameObject(ContainerName);
            Undo.RegisterCreatedObjectUndo(container, "Generar árboles");
            container.transform.SetParent(transform, false);

            var rng = new System.Random(seed);
            float R() => (float)rng.NextDouble();

            var placed = new List<Vector3>();

            // Lo que ya generaron los otros TreeScatter de la lista (ej. los árboles), para no encimarnos.
            var others = new List<Vector3>();
            foreach (var other in avoidOthers)
            {
                if (other == null || other == this) continue;
                Transform gen = other.transform.Find(ContainerName);
                if (gen == null) continue;
                foreach (Transform child in gen)
                    others.Add(child.position);
            }

            int attempts = count * 15, made = 0;
            float hx = areaSize.x * 0.5f, hz = areaSize.y * 0.5f;

            for (int i = 0; i < attempts && made < count; i++)
            {
                // Punto al azar dentro del rectángulo (en local → mundo).
                Vector3 local = new Vector3((R() * 2f - 1f) * hx, 0f, (R() * 2f - 1f) * hz);
                Vector3 world = transform.TransformPoint(local);

                // Densidad: en la franja del borde siempre; adentro solo a veces.
                float distToEdge = Mathf.Min(hx - Mathf.Abs(local.x), hz - Mathf.Abs(local.z));
                if (distToEdge > borderBand && R() > innerDensity)
                    continue;

                if (InNoGoZone(world) || TooClose(world, placed) || TooCloseToOthers(world, others))
                    continue;

                // Apoyar en el suelo: rayo desde arriba hacia abajo. Nos quedamos con el impacto MÁS BAJO,
                // así no se "sube" encima de la pared invisible de la valla u otro collider.
                RaycastHit[] hits = Physics.RaycastAll(world + Vector3.up * 50f, Vector3.down, 100f, groundMask);
                if (hits.Length > 0)
                {
                    float lowest = float.MaxValue;
                    foreach (var h in hits) lowest = Mathf.Min(lowest, h.point.y);
                    world.y = lowest;
                }

                GameObject prefab = prefabs[rng.Next(prefabs.Count)];
                var tree = (GameObject)PrefabUtility.InstantiatePrefab(prefab, container.transform);
                tree.transform.position = world;
                tree.transform.rotation = Quaternion.Euler(0f, R() * 360f, 0f);
                float s = Mathf.Lerp(scaleRange.x, scaleRange.y, R());
                tree.transform.localScale = Vector3.one * s;

                if (addTrunkCollider)
                {
                    var cap = tree.AddComponent<CapsuleCollider>();
                    cap.radius = trunkRadius / s;          // compensamos la escala para que el tronco
                    cap.height = trunkHeight / s;          // tenga siempre el mismo tamaño en metros
                    cap.center = new Vector3(0f, cap.height * 0.5f, 0f);
                }

                tree.isStatic = true;
                placed.Add(world);
                made++;
            }

            Debug.Log($"[TreeScatter] Generados {made} de {count} (el resto no cupo por zonas prohibidas o espacio).");
        }

        [ContextMenu("Borrar")]
        void Clear()
        {
            Transform old = transform.Find(ContainerName);
            if (old != null)
                Undo.DestroyObjectImmediate(old.gameObject);
        }
#endif

        bool InNoGoZone(Vector3 p)
        {
            foreach (var c in noGoCircles)
                if (FlatDistance(p, c.center) < c.radius)
                    return true;

            for (int i = 0; i + 1 < pathPoints.Count; i++)
                if (DistanceToSegment(p, pathPoints[i], pathPoints[i + 1]) < pathClearance)
                    return true;

            return false;
        }

        bool TooClose(Vector3 p, List<Vector3> placed)
        {
            foreach (var q in placed)
                if (FlatDistance(p, q) < minSpacing)
                    return true;
            return false;
        }

        bool TooCloseToOthers(Vector3 p, List<Vector3> others)
        {
            foreach (var q in others)
                if (FlatDistance(p, q) < avoidDistance)
                    return true;
            return false;
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f; b.y = 0f;
            return Vector3.Distance(a, b);
        }

        /// <summary>Distancia (en el plano XZ) de un punto a un segmento: para saber si cae sobre el camino.</summary>
        static float DistanceToSegment(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0f;
            Vector3 ab = b - a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / Mathf.Max(ab.sqrMagnitude, 0.0001f));
            return Vector3.Distance(p, a + ab * t);
        }

        void OnDrawGizmosSelected()
        {
            // Área (verde), zonas prohibidas (rojo) y camino (café), para ver todo en la vista Scene.
            Gizmos.color = new Color(0.3f, 0.8f, 0.4f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(areaSize.x, 0.1f, areaSize.y));
            Gizmos.DrawWireCube(Vector3.zero, new Vector3(areaSize.x - borderBand * 2f, 0.1f, areaSize.y - borderBand * 2f));

            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.color = new Color(1f, 0.3f, 0.3f);
            foreach (var c in noGoCircles)
                DrawCircle(c.center, c.radius);

            Gizmos.color = new Color(0.7f, 0.5f, 0.3f);
            for (int i = 0; i + 1 < pathPoints.Count; i++)
            {
                Gizmos.DrawLine(pathPoints[i], pathPoints[i + 1]);
                Gizmos.DrawWireSphere(pathPoints[i], pathClearance * 0.3f);
            }
        }

        static void DrawCircle(Vector3 center, float radius)
        {
            const int segments = 32;
            Vector3 prev = center + new Vector3(radius, 0f, 0f);
            for (int i = 1; i <= segments; i++)
            {
                float a = i / (float)segments * Mathf.PI * 2f;
                Vector3 next = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
                Gizmos.DrawLine(prev, next);
                prev = next;
            }
        }
    }
}
