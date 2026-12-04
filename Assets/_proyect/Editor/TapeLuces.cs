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
    /// TAPE → 6 Luces y velas
    ///  1) "Luces_Casa" (dentro de Presente): una lámpara por pieza de la casa nueva + la Spot Ligth que ya había.
    ///     Le pone el componente HouseLights (parpadeo por luz + apagón) y lo conecta al MimicAttackSequence.
    ///     Las lámparas nuevas se agregan a las "Night Lamps" del DayNightCycle (se prenden a las 19:00 como la otra).
    ///  2) Velas alrededor del círculo ritual del ático (y del círculo del pasado, en la cinta),
    ///     con llama (prefab CandleFlame de XRI Examples) y UNA luz por círculo con CandleFlicker.
    /// Se puede correr las veces que quieras: borra lo que creó antes y lo vuelve a poner.
    /// </summary>
    public static class TapeLuces
    {
        // ------------------------------------------------------------------ LÁMPARAS (posiciones del MUNDO)
        // Plano de la casa nueva (cielo del 1er piso ~2.5 m, piso del ático ~2.63 m).
        struct Lampara
        {
            public string nombre; public Vector3 pos; public float rango, intensidad;
            public Lampara(string n, float x, float y, float z, float r, float i) { nombre = n; pos = new Vector3(x, y, z); rango = r; intensidad = i; }
        }

        static readonly Lampara[] Lamparas =
        {
            new Lampara("Luz_Living",        -1.8f, 2.3f,  7.4f, 6.0f, 1.0f),   // pieza grande de la entrada
            new Lampara("Luz_Living_Der",     3.6f, 2.3f,  8.8f, 5.0f, 0.8f),   // lado derecho del living
            new Lampara("Luz_Cocina",         3.6f, 2.3f, 14.8f, 5.5f, 1.0f),   // sobre la mesa de la cocina
            new Lampara("Luz_Pieza_1",       -4.0f, 2.3f, 11.2f, 4.0f, 0.7f),   // pieza izquierda adelante
            new Lampara("Luz_Pieza_2",       -4.0f, 2.3f, 15.5f, 4.5f, 0.7f),   // pieza izquierda atrás
            new Lampara("Luz_Pieza_Atras",    0.2f, 2.3f, 15.9f, 4.0f, 0.6f),   // pieza de atrás (detrás de la tele)
            new Lampara("Luz_Pasillo",       -1.95f, 2.3f, 14.4f, 3.5f, 0.6f),  // pasillo, abajo de la escalera
            new Lampara("Luz_Atico",          1.4f, 4.0f, 14.3f, 5.0f, 0.35f),  // ampolleta pelada sobre la mesa del ático
        };

        // Luz cálida de ampolleta vieja (~2700 K).
        static readonly Color ColorAmpolleta = new Color(1f, 0.78f, 0.55f);

        // ------------------------------------------------------------------ VELAS
        const string CandleFbx = "Assets/XRI_Examples/Props/Models/Candle_Small_Round.fbx";
        const string FlamePrefab = "Assets/XRI_Examples/Props/Prefabs/CandleFlame.prefab";
        static readonly Color ColorVela = new Color(1f, 0.55f, 0.25f);

        [MenuItem("TAPE/6  Luces y velas", priority = 40)]
        static void LucesYVelas()
        {
            var presente = Buscar("Presente");
            if (presente == null) { Debug.LogWarning("[TAPE] No encontré 'Presente'."); return; }

            // ================= 1) LUCES DE LA CASA =================
            var root = Buscar("Luces_Casa");
            if (root == null)
            {
                root = new GameObject("Luces_Casa");
                Undo.RegisterCreatedObjectUndo(root, "Luces");
            }
            // Dentro de Presente: así se apaga junto con la casa cuando entras a la cinta (como la Spot Ligth).
            Undo.SetTransformParent(root.transform, presente.transform, "Luces");
            root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

            // Borrar las lámparas que este menú creó antes.
            foreach (Transform t in root.transform.Cast<Transform>().ToList())
                if (t.name.StartsWith("Luz_")) Undo.DestroyObjectImmediate(t.gameObject);

            // La Spot Ligth de la pieza de la tele entra al sistema (no se pierden sus referencias).
            var spot = Buscar("Spot Ligth");
            if (spot != null && spot.transform.parent != root.transform)
                Undo.SetTransformParent(spot.transform, root.transform, "Luces");

            var nuevas = new List<Light>();
            foreach (var l in Lamparas)
            {
                var go = new GameObject(l.nombre);
                Undo.RegisterCreatedObjectUndo(go, "Luces");
                go.transform.SetParent(root.transform, false);
                go.transform.position = l.pos;
                var luz = go.AddComponent<Light>();
                luz.type = LightType.Point;
                luz.color = ColorAmpolleta;
                luz.range = l.rango;
                luz.intensity = l.intensidad;
                luz.shadows = LightShadows.None;        // Quest: sin sombras en las lámparas (rendimiento)
                luz.renderMode = LightRenderMode.Auto;
                nuevas.Add(luz);
            }

            var sistema = root.GetComponent<Tape0317.Core.HouseLights>();
            if (sistema == null) sistema = Undo.AddComponent<Tape0317.Core.HouseLights>(root);

            // Conectar al ataque del Mimic (parpadeo por luz + apagón).
            var ataque = Object.FindFirstObjectByType<Tape0317.Enemy.MimicAttackSequence>(FindObjectsInactive.Include);
            if (ataque != null)
            {
                var so = new SerializedObject(ataque);
                var p = so.FindProperty("lightSystem");
                if (p != null) { p.objectReferenceValue = sistema; so.ApplyModifiedProperties(); }
                else Debug.LogWarning("[TAPE] Tu MimicAttackSequence no tiene el campo 'Light System': reemplázalo por el nuevo.", ataque);
            }

            // Que las lámparas nuevas se prendan a las 19:00 igual que la Spot Ligth.
            var dia = Object.FindFirstObjectByType<Tape0317.Core.DayNightCycle>(FindObjectsInactive.Include);
            if (dia != null)
            {
                var so = new SerializedObject(dia);
                var arr = so.FindProperty("nightLamps");
                if (arr != null)
                {
                    // Sacar referencias muertas (lámparas borradas en una corrida anterior) y agregar las nuevas.
                    for (int i = arr.arraySize - 1; i >= 0; i--)
                        if (arr.GetArrayElementAtIndex(i).objectReferenceValue == null) arr.DeleteArrayElementAtIndex(i);
                    foreach (var luz in nuevas)
                    {
                        arr.InsertArrayElementAtIndex(arr.arraySize);
                        arr.GetArrayElementAtIndex(arr.arraySize - 1).objectReferenceValue = luz;
                    }
                    so.ApplyModifiedProperties();
                }
            }

            // ================= 2) VELAS =================
            int velas = 0;
            velas += Velas("Simbolo_Ritual_Atico", presente.transform, "Velas_Ritual_Atico", 5);
            var pasado = Buscar("Pasado_cinta");
            if (pasado != null) velas += Velas("Simbolo_Ritual", pasado.transform, "Velas_Ritual_Pasado", 7);

            EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
            Debug.Log($"<b>[TAPE]</b> 6) Listo: {nuevas.Count} lámparas nuevas en 'Luces_Casa' (+ Spot Ligth) y {velas} velas. Guarda con Ctrl+S.");
        }

        // Pone "cuantas" velas alrededor del círculo, con llama, y UNA luz al medio que tiembla.
        static int Velas(string simbolo, Transform padre, string nombreGrupo, int cuantas)
        {
            var s = Buscar(simbolo);
            if (s == null) { Debug.LogWarning($"[TAPE] No encontré '{simbolo}': no puse velas ahí."); return 0; }

            var viejo = padre.Find(nombreGrupo);
            if (viejo != null) Undo.DestroyObjectImmediate(viejo.gameObject);

            var candleModel = AssetDatabase.LoadAssetAtPath<GameObject>(CandleFbx);
            var flame = AssetDatabase.LoadAssetAtPath<GameObject>(FlamePrefab);

            // El grupo se arma SUELTO (activo) y al final se mete en su padre: si el padre está apagado
            // (ej. "Pasado_cinta" en el editor), Unity no puede medir los objetos apagados.
            var grupo = new GameObject(nombreGrupo);
            Undo.RegisterCreatedObjectUndo(grupo, "Velas");

            // Centro y tamaño del círculo: el símbolo es un plano (Quad de 1 x 1 escalado).
            var r = s.GetComponent<Renderer>();
            bool medible = r != null && r.bounds.size.sqrMagnitude > 0.0001f;
            Vector3 centro = medible ? r.bounds.center : s.transform.position;
            float ancho = medible ? Mathf.Max(r.bounds.size.x, r.bounds.size.z)
                                  : Mathf.Max(Mathf.Abs(s.transform.lossyScale.x), Mathf.Abs(s.transform.lossyScale.y));
            float radio = ancho * 0.42f;                         // justo en el borde del círculo dibujado
            float piso = medible ? r.bounds.max.y : s.transform.position.y;
            grupo.transform.position = new Vector3(centro.x, piso, centro.z);

            for (int i = 0; i < cuantas; i++)
            {
                float ang = (i / (float)cuantas) * Mathf.PI * 2f + Mathf.PI * 0.5f;   // como las puntas de una estrella
                Vector3 pos = new Vector3(centro.x + Mathf.Cos(ang) * radio, piso, centro.z + Mathf.Sin(ang) * radio);
                float alto = Random.Range(0.10f, 0.18f);            // cada vela de un alto distinto (más real)

                GameObject vela;
                if (candleModel != null)
                {
                    vela = (GameObject)PrefabUtility.InstantiatePrefab(candleModel);
                    var b = Limites(vela);
                    if (b.size.y > 0.0001f) vela.transform.localScale *= alto / b.size.y;
                }
                else
                {
                    // Sin el modelo de XRI: un cilindro color cera.
                    vela = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
                    Object.DestroyImmediate(vela.GetComponent<Collider>());
                    vela.transform.localScale = new Vector3(0.05f, alto * 0.5f, 0.05f);
                }
                Undo.RegisterCreatedObjectUndo(vela, "Velas");
                vela.name = $"Vela_{i + 1}";
                vela.transform.SetParent(grupo.transform, true);
                vela.transform.rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f) * vela.transform.rotation;
                var bv = Limites(vela);
                vela.transform.position += pos - new Vector3(bv.center.x, bv.min.y, bv.center.z);

                // Llama arriba de la vela.
                if (flame != null)
                {
                    var f = (GameObject)PrefabUtility.InstantiatePrefab(flame);
                    Undo.RegisterCreatedObjectUndo(f, "Velas");
                    f.name = "Llama";
                    f.transform.SetParent(vela.transform, true);
                    f.transform.position = new Vector3(pos.x, Limites(vela).max.y + 0.01f, pos.z);
                }
            }

            // UNA luz para todo el círculo (más barato en Quest que una por vela) que tiembla como fuego.
            var luzGo = new GameObject("Luz_Velas");
            Undo.RegisterCreatedObjectUndo(luzGo, "Velas");
            luzGo.transform.SetParent(grupo.transform, false);
            luzGo.transform.position = new Vector3(centro.x, piso + 0.35f, centro.z);
            var luz = luzGo.AddComponent<Light>();
            luz.type = LightType.Point;
            luz.color = ColorVela;
            luz.range = radio * 2.2f;
            luz.intensity = 1.2f;
            luz.shadows = LightShadows.None;
            luzGo.AddComponent<Tape0317.Utils.CandleFlicker>();

            Undo.SetTransformParent(grupo.transform, padre, "Velas");   // ahora sí, a su lugar (mantiene la posición)
            Debug.Log($"[TAPE] {cuantas} velas alrededor de '{simbolo}' (radio {radio:0.00} m).", grupo);
            return cuantas;
        }

        // ------------------------------------------------------------------ AYUDANTES
        static Bounds Limites(GameObject go)
        {
            var rs = go.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled && !(x is ParticleSystemRenderer)).ToArray();
            if (rs.Length == 0) return new Bounds(go.transform.position, Vector3.zero);
            var b = rs[0].bounds;
            foreach (var x in rs) b.Encapsulate(x.bounds);
            return b;
        }

        static GameObject Buscar(string nombre) =>
            SceneManager.GetActiveScene().GetRootGameObjects()
                .SelectMany(g => g.GetComponentsInChildren<Transform>(true))
                .FirstOrDefault(t => t.name == nombre)?.gameObject;
    }
}
#endif
