using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;

namespace Planetitas.EditorTools
{
    /// <summary>Ventana para ajustar el salto, la gravedad y las estrellas de energía.</summary>
    public class AjustesJuegoWindow : EditorWindow
    {
        const string Folder = "Assets/Scripts/Editor/AjustesJuego";
        const string AssetFolder = "Assets/Resources";
        const string AssetPath = AssetFolder + "/" + JumpGameSettings.ResourcePath + ".asset";

        JumpGameSettings settings;
        SerializedObject serialized;
        Label jumpInfo, energyInfo, footerHint;
        HelpBox startWarning, maxWarning, energyWarning;

        // La energía máxima no se edita aquí: se lee del juego para las señales.
        float maxEnergy;
        bool hasEnergyRules;

        Button recordButton;
        // Últimos ajustes aceptados: si un cambio a mitad de partida saca de la dificultad de la partida, se vuelve a ellos.
        string ultimosAjustesValidos;

        [MenuItem("Tools/Planetitas/Ajustes del juego")]
        public static void Open()
        {
            var window = GetWindow<AjustesJuegoWindow>();
            window.titleContent = new GUIContent("Ajustes Planetitas");
            window.minSize = new Vector2(360f, 420f);
        }

        public void CreateGUI()
        {
            var tree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(Folder + "/AjustesJuegoWindow.uxml");
            if (tree == null)
            {
                rootVisualElement.Add(new HelpBox("No se encontró " + Folder + "/AjustesJuegoWindow.uxml.", HelpBoxMessageType.Error));
                return;
            }
            tree.CloneTree(rootVisualElement);

            settings = LoadOrCreateSettings();
            serialized = new SerializedObject(settings);

            var root = rootVisualElement;
            jumpInfo = root.Q<Label>("jumpInfo");
            footerHint = root.Q<Label>("footerHint");
            startWarning = root.Q<HelpBox>("startWarning");
            maxWarning = root.Q<HelpBox>("maxWarning");
            energyInfo = root.Q<Label>("energyInfo");
            energyWarning = root.Q<HelpBox>("energyWarning");
            root.Q<Button>("resetButton").clicked += ResetToDefaults;
            recordButton = root.Q<Button>("recordButton");
            recordButton.clicked += ReiniciarRecord;
            ReadEnergyRules();
            ultimosAjustesValidos = JsonUtility.ToJson(settings);
            // el botón del récord sigue el estado de la partida (se desactiva mientras se juega)
            root.schedule.Execute(UpdateRecordButton).Every(200);

            // Bind conecta cada campo con su binding-path y da Ctrl+Z gratis.
            root.Bind(serialized);
            root.TrackSerializedObjectValue(serialized, _ => OnSettingsChanged());
            Refresh();
        }

        static JumpGameSettings LoadOrCreateSettings()
        {
            var existing = AssetDatabase.LoadAssetAtPath<JumpGameSettings>(AssetPath);
            if (existing != null) return existing;

            if (!AssetDatabase.IsValidFolder(AssetFolder))
                AssetDatabase.CreateFolder("Assets", "Resources");
            var created = CreateInstance<JumpGameSettings>();
            AssetDatabase.CreateAsset(created, AssetPath);
            AssetDatabase.SaveAssets();
            Debug.Log("Planetitas: creado " + AssetPath + " con los valores por defecto.");
            return created;
        }

        void OnSettingsChanged()
        {
            // la distancia máxima nunca puede ser menor que la inicial
            if (settings.maxOrbSpacing < settings.startOrbSpacing)
            {
                Undo.RecordObject(settings, "Ajustar distancia máxima");
                settings.maxOrbSpacing = settings.startOrbSpacing;
                EditorUtility.SetDirty(settings);
                serialized.Update();
            }
            MantenerDificultadDePartida();
            Refresh();
        }

        /// <summary>
        /// Durante una partida los ajustes se pueden cambiar, pero sin salir de la dificultad
        /// con la que empezó: si un cambio la saca de ese rango, se deshace.
        /// </summary>
        void MantenerDificultadDePartida()
        {
            var game = PartidaEnCurso();
            if (game != null && hasEnergyRules && settings.CalcularDificultad(maxEnergy) != game.DificultadActual)
            {
                JsonUtility.FromJsonOverwrite(ultimosAjustesValidos, settings);
                EditorUtility.SetDirty(settings);
                serialized.Update();
                return;
            }
            ultimosAjustesValidos = JsonUtility.ToJson(settings);
        }

        /// <summary>El juego, si hay una partida en curso en Play; si no, null.</summary>
        static EnergyJumpGame PartidaEnCurso()
        {
            if (!EditorApplication.isPlaying) return null;
            var game = Object.FindAnyObjectByType<EnergyJumpGame>();
            return game != null && game.PartidaEnCurso ? game : null;
        }

        Dificultad DificultadParaRecord()
        {
            var game = EditorApplication.isPlaying ? Object.FindAnyObjectByType<EnergyJumpGame>() : null;
            if (game != null) return game.DificultadActual;
            return settings.CalcularDificultad(hasEnergyRules ? maxEnergy : float.PositiveInfinity);
        }

        void UpdateRecordButton()
        {
            if (recordButton == null || settings == null) return;
            recordButton.text = $"Reiniciar récord ({DificultadParaRecord().Nombre()})";
            recordButton.SetEnabled(PartidaEnCurso() == null); // no se puede borrar a mitad de partida
        }

        void ReiniciarRecord()
        {
            if (PartidaEnCurso() != null) return;
            DificultadParaRecord().BorrarRecord();
            UpdateRecordButton();
        }

        void Refresh()
        {
            float first = settings.FirstJumpHeight;
            float max = settings.MaxJumpHeight;
            jumpInfo.text = $"Altura del primer salto: {first:0.0} m   ·   con impulso máximo: {max:0.0} m";

            SetWarning(startWarning, settings.startOrbSpacing > first,
                $"La distancia inicial ({settings.startOrbSpacing:0.0} m) es mayor que el primer salto ({first:0.0} m): al empezar necesitarás varios saltos por estrella.");
            SetWarning(maxWarning, settings.maxOrbSpacing > max,
                $"La distancia máxima ({settings.maxOrbSpacing:0.0} m) supera lo que sube un salto con impulso máximo ({max:0.0} m): arriba será muy difícil no quedarse sin energía.");

            RefreshEnergy();

            footerHint.text = EditorApplication.isPlaying
                ? "En Play: los cambios se aplican al instante y se conservan al parar."
                : "Los cambios se guardan en " + AssetPath + ".";
        }

        void RefreshEnergy()
        {
            float orb = settings.orbEnergy;
            float jumpCost = settings.jumpCost;
            if (!hasEnergyRules || maxEnergy <= 0f)
            {
                energyInfo.text = $"Cada salto cuesta {jumpCost:0} de energía y cada estrella recarga {orb:0}.";
                SetWarning(energyWarning, false, "");
                return;
            }

            energyInfo.text = jumpCost > 0f
                ? $"Con la barra llena ({maxEnergy:0}) caben {Mathf.FloorToInt(maxEnergy / jumpCost)} saltos.\n" +
                  $"Cada estrella recarga {orb:0}: {orb / jumpCost:0.#} saltos, el {Mathf.Min(1f, orb / maxEnergy):0%} de la barra."
                : $"Saltar no gasta energía. Cada estrella recarga {orb:0}, el {Mathf.Min(1f, orb / maxEnergy):0%} de la barra.";

            if (jumpCost > maxEnergy)
            {
                energyWarning.messageType = HelpBoxMessageType.Error;
                SetWarning(energyWarning, true,
                    $"Imposible: un salto cuesta {jumpCost:0}, más que la barra llena ({maxEnergy:0}); nunca podrás saltar.");
            }
            else if (orb <= 0f)
            {
                energyWarning.messageType = HelpBoxMessageType.Error;
                SetWarning(energyWarning, true,
                    "Imposible: las estrellas no recargan nada y la energía baja sola con el tiempo; siempre te quedarás sin energía.");
            }
            else if (orb < jumpCost)
            {
                energyWarning.messageType = HelpBoxMessageType.Warning;
                SetWarning(energyWarning, true,
                    $"Casi imposible: cada estrella da menos energía ({orb:0}) de lo que cuesta un salto ({jumpCost:0}); recogerla no alcanza ni para el siguiente salto.");
            }
            else if (jumpCost <= 0f)
            {
                energyWarning.messageType = HelpBoxMessageType.Warning;
                SetWarning(energyWarning, true,
                    "Demasiado fácil: saltar no gasta energía; solo se pierde con el tiempo.");
            }
            else if (orb >= maxEnergy)
            {
                energyWarning.messageType = HelpBoxMessageType.Warning;
                SetWarning(energyWarning, true,
                    $"Demasiado fácil: una sola estrella llena toda la barra ({maxEnergy:0}).");
            }
            else
            {
                SetWarning(energyWarning, false, "");
            }
        }

        /// <summary>
        /// Lee la energía máxima del juego. En Play usa la partida en curso;
        /// fuera de Play, un componente temporal (no corre Awake, así que no crea nada en la escena).
        /// </summary>
        void ReadEnergyRules()
        {
            hasEnergyRules = false;
            var live = Object.FindAnyObjectByType<EnergyJumpGame>();
            if (live != null)
            {
                (maxEnergy, hasEnergyRules) = (live.maxEnergy, true);
                return;
            }
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;

            var temp = new GameObject("EnergyRules") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var game = temp.AddComponent<EnergyJumpGame>();
                (maxEnergy, hasEnergyRules) = (game.maxEnergy, true);
            }
            finally
            {
                DestroyImmediate(temp);
            }
        }

        static void SetWarning(HelpBox box, bool show, string message)
        {
            box.text = message;
            box.EnableInClassList("hidden", !show);
        }

        void ResetToDefaults()
        {
            Undo.RecordObject(settings, "Restaurar ajustes de Planetitas");
            settings.ResetToDefaults();
            EditorUtility.SetDirty(settings);
            serialized.Update();
            MantenerDificultadDePartida();
            Refresh();
        }

        void OnEnable() => EditorApplication.playModeStateChanged += OnPlayModeChanged;

        void OnDisable()
        {
            EditorApplication.playModeStateChanged -= OnPlayModeChanged;
            Save();
        }

        void OnLostFocus() => Save();

        void OnPlayModeChanged(PlayModeStateChange change)
        {
            Save();
            if (jumpInfo == null) return;
            if (change == PlayModeStateChange.EnteredPlayMode || change == PlayModeStateChange.EnteredEditMode)
                ReadEnergyRules();
            Refresh();
        }

        void Save()
        {
            if (settings != null) AssetDatabase.SaveAssetIfDirty(settings);
        }
    }
}
