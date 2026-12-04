#if UNITY_EDITOR
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Tape0317.EditorTools
{
    /// <summary>
    /// TAPE → 7 Cajas en el ático
    /// Reparte cajas (Caja.fbx y CajaOpen.fbx) por el ático al azar, como el TreeScatter de los árboles, pero:
    ///  - NO tapan el círculo ritual, ni la mesa de la cinta, ni el hoyo de la escalera (ni la salida de ella).
    ///  - Cada caja cabe bajo el techo inclinado (el tamaño se ajusta a la altura que hay en ese punto).
    ///  - No se montan unas con otras; algunas quedan apiladas donde el techo lo permite.
    ///  - Tienen collider (no se atraviesan).
    /// Siempre sale el mismo resultado (semilla fija). Cambia "Semilla" para otro orden, y "Cantidad" para más o menos.
    /// Se puede correr las veces que quieras: borra las cajas anteriores y las vuelve a poner.
    /// </summary>
    public static class TapeCajasAtico
    {
        const int Cantidad = 30;          // cuántas cajas en el piso (las apiladas van aparte)
        const int Semilla = 317;          // cambia el número para otra distribución
        const float ProbApilar = 0.3f;    // probabilidad de poner una caja más chica encima de otra

        const string ObjFbxDir = "Assets/_proyect/Prefabs/Nuestros/Objetos";
        static readonly string[] Modelos = { "Caja", "Caja", "CajaOpen" };   // más cerradas que abiertas

        // Zona del ático donde se busca lugar (mundo). Dentro de las murallas.
        const float XMin = -4.6f, XMax = 4.2f, ZMin = 6.0f, ZMax = 17.4f;

        // Hoyo de la escalera + espacio para bajarse de ella y caminar (mundo).
        static readonly Rect ZonaEscalera = Rect.MinMaxRect(-3.4f, 13.4f, 1.0f, 17.8f);

        // Altura libre bajo el techo del ático (m sobre el piso), medida del FBX de la casa:
        // la cumbrera está en X ≈ -2 (1.4 m libres) y el techo baja hacia los dos lados.
        static float Techo(float x) => x <= -2f ? 1.4f - (-2f - x) * 0.433f : 1.4f - (x + 2f) * 0.2f;

        [MenuItem("TAPE/7  Cajas en el ático", priority = 41)]
        static void CajasAtico()
        {
            if (!TapeProteger.Ok("7 Cajas en el ático", "Cajas_Atico")) return;   // si ya hay cajas, pregunta antes
            // Las 2 cajas viejas de "3 Muebles" quedaban DENTRO del círculo: se sacan (este menú las reemplaza).
            foreach (var n in new[] { "Caja", "CajaOpen" })
            {
                var muebles = Buscar("Muebles_Casa");
                var vieja = muebles != null ? muebles.transform.Find(n) : null;
                if (vieja != null) Undo.DestroyObjectImmediate(vieja.gameObject);
            }

            // v4.1: las cajas pueden estar en cualquier parte (ahora en la raíz, para que existan también en el pasado).
            // El grupo nuevo queda en el MISMO padre que tenía el viejo (no se vuelve a meter a Presente).
            var grupoViejo = Buscar("Cajas_Atico");
            Transform padre = grupoViejo != null ? grupoViejo.transform.parent : null;
            if (grupoViejo != null) Undo.DestroyObjectImmediate(grupoViejo);
            var grupo = new GameObject("Cajas_Atico");
            Undo.RegisterCreatedObjectUndo(grupo, "Cajas");
            if (padre != null) Undo.SetTransformParent(grupo.transform, padre, "Cajas");

            // ---- Lo que hay que dejar libre ----
            float piso = PisoAtico();

            Vector2 cCirculo = new Vector2(-0.3f, 11.8f); float rCirculo = 2.4f;
            var simbolo = Buscar("Simbolo_Ritual_Atico");
            var rs = simbolo != null ? simbolo.GetComponent<Renderer>() : null;
            if (rs != null && rs.bounds.size.sqrMagnitude > 0.0001f)
            {
                cCirculo = new Vector2(rs.bounds.center.x, rs.bounds.center.z);
                rCirculo = Mathf.Max(rs.bounds.size.x, rs.bounds.size.z) * 0.5f;
            }
            rCirculo += 0.35f;   // margen para caminar alrededor del círculo

            Vector2 cMesa = new Vector2(1.41f, 14.27f);
            var mesa = Buscar("Mesa_Atico");
            if (mesa != null) cMesa = new Vector2(mesa.transform.position.x, mesa.transform.position.z);
            const float rMesa = 1.3f;   // espacio para llegar a la mesa y tomar la cinta

            // ---- Repartir ----
            var prefabs = Modelos.Select(m => AssetDatabase.LoadAssetAtPath<GameObject>($"{ObjFbxDir}/{m}.fbx")).ToArray();
            if (prefabs.Any(p => p == null)) { Debug.LogWarning("[TAPE] No encontré Caja.fbx o CajaOpen.fbx."); return; }

            var estado = Random.state;
            Random.InitState(Semilla);

            var ocupado = new List<Rect>();
            var puestas = new List<GameObject>();
            int intentos = 0;
            while (puestas.Count < Cantidad && intentos < 600)
            {
                intentos++;
                float x = Random.Range(XMin, XMax), z = Random.Range(ZMin, ZMax);
                var p2 = new Vector2(x, z);
                if (Vector2.Distance(p2, cCirculo) < rCirculo) continue;
                if (Vector2.Distance(p2, cMesa) < rMesa) continue;
                if (ZonaEscalera.Contains(p2)) continue;

                // Tamaño: lo que permita el techo en ese punto (máx 0.75 m de lado largo).
                float libre = Techo(x) - 0.08f;
                if (libre < 0.28f) continue;
                float tam = Random.Range(0.35f, Mathf.Clamp(libre, 0.36f, 0.75f));

                var caja = Crear(prefabs[Random.Range(0, prefabs.Length)], grupo.transform, x, piso, z, tam);
                if (!Cabe(caja, ocupado, cCirculo, rCirculo, cMesa, rMesa))
                {
                    Object.DestroyImmediate(caja);
                    continue;
                }
                ocupado.Add(Huella(caja, 0.05f));
                puestas.Add(caja);
            }

            // ---- Algunas apiladas (más chicas, solo donde el techo deja) ----
            int apiladas = 0;
            foreach (var abajo in puestas.ToList())
            {
                if (Random.value > ProbApilar) continue;
                var b = Limites(abajo);
                var arriba = Crear(prefabs[Random.Range(0, prefabs.Length)], grupo.transform,
                                   b.center.x + Random.Range(-0.05f, 0.05f), b.max.y, b.center.z + Random.Range(-0.05f, 0.05f),
                                   Mathf.Max(b.size.x, b.size.z) * Random.Range(0.55f, 0.75f));
                if (!BajoTecho(arriba, piso)) { Object.DestroyImmediate(arriba); continue; }
                apiladas++;
            }

            Random.state = estado;

            // Colliders: que no se atraviesen.
            foreach (var mf in grupo.GetComponentsInChildren<MeshFilter>(true))
                if (mf.GetComponent<Collider>() == null) mf.gameObject.AddComponent<MeshCollider>();
            foreach (var t in grupo.GetComponentsInChildren<Transform>(true))
                GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 7) {puestas.Count} cajas en el ático + {apiladas} apiladas (en 'Cajas_Atico'). " +
                      "No tapan el círculo, la mesa ni la escalera. Guarda con Ctrl+S.", grupo);
        }

        // Crea una caja, la escala a "tam" (lado más largo), con un giro al azar, apoyada en "y".
        static GameObject Crear(GameObject prefab, Transform padre, float x, float y, float z, float tam)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            Undo.RegisterCreatedObjectUndo(go, "Caja");
            go.name = prefab.name;

            // Giro: casi siempre "derechas" con la casa (0/90/180/270) y un poco chuecas; a veces cualquier ángulo.
            float yaw = Random.value < 0.7f ? Random.Range(0, 4) * 90f + Random.Range(-12f, 12f) : Random.Range(0f, 360f);
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f) * prefab.transform.rotation;

            var b = Limites(go);
            float largo = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            if (largo > 0.0001f) go.transform.localScale *= tam / largo;

            b = Limites(go);
            go.transform.position += new Vector3(x - b.center.x, y - b.min.y, z - b.center.z);
            go.transform.SetParent(padre, true);
            return go;
        }

        static bool Cabe(GameObject caja, List<Rect> ocupado, Vector2 cCirculo, float rCirculo, Vector2 cMesa, float rMesa)
        {
            var h = Huella(caja, 0f);
            // Dentro de la zona y sin pisar nada de lo que hay que dejar libre (se revisan las 4 esquinas).
            foreach (var e in new[] { h.min, h.max, new Vector2(h.xMin, h.yMax), new Vector2(h.xMax, h.yMin) })
            {
                if (e.x < XMin || e.x > XMax || e.y < ZMin || e.y > ZMax) return false;
                if (Vector2.Distance(e, cCirculo) < rCirculo) return false;
                if (Vector2.Distance(e, cMesa) < rMesa) return false;
                if (ZonaEscalera.Contains(e)) return false;
            }
            if (ocupado.Any(o => o.Overlaps(h))) return false;
            return BajoTecho(caja, Limites(caja).min.y);
        }

        // ¿La caja cabe bajo el techo inclinado? Se revisa el lado de la caja que queda más cerca de la pared.
        static bool BajoTecho(GameObject caja, float piso)
        {
            var b = Limites(caja);
            float techoY = PisoAticoCache + Mathf.Min(Techo(b.min.x), Techo(b.max.x));
            return b.max.y < techoY - 0.05f;
        }

        static Rect Huella(GameObject go, float margen)
        {
            var b = Limites(go);
            return Rect.MinMaxRect(b.min.x - margen, b.min.z - margen, b.max.x + margen, b.max.z + margen);
        }

        // ------------------------------------------------------------------ AYUDANTES
        static float PisoAticoCache = 2.632f;

        static float PisoAtico()
        {
            var casa = Buscar("Cabana_Optimizada");
            var piso = casa != null ? casa.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Piso.001") : null;
            var r = piso != null ? piso.GetComponent<Renderer>() : null;
            PisoAticoCache = r != null ? r.bounds.max.y : 2.632f;
            return PisoAticoCache;
        }

        static Bounds Limites(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            return b;
        }

        static GameObject Buscar(string nombre) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == nombre)?.gameObject;
    }
}
#endif
