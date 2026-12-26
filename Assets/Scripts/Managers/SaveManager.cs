using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

public class SaveManager : MonoBehaviour
{
    private const float AutoSaveIntervalSeconds = 15f;
    private const float SaveAfterChangeSeconds = 0.25f;

    private static SaveManager instance;

    private readonly Dictionary<string, ObjectBuildable> buildablesById =
        new Dictionary<string, ObjectBuildable>(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, Expansion> expansionsById =
        new Dictionary<string, Expansion>(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, Train> trainsById =
        new Dictionary<string, Train>(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, StaffMember> staffById =
        new Dictionary<string, StaffMember>(StringComparer.OrdinalIgnoreCase);

    private Coroutine initialLoadRoutine;
    private bool hasAttemptedInitialLoad;
    private bool isApplyingSave;

    private readonly Dictionary<string, GameObject> litterByName = new Dictionary<string, GameObject>();
    private float saveAt = -1f;

    /// The station is there, from the save or as a new player finds it.
    public static bool IsStationReady { get; private set; }

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] private static extern string CyberStationRead();
    [DllImport("__Internal")] private static extern void CyberStationWrite(string text);
    [DllImport("__Internal")] private static extern void CyberStationWatch();
#else
    private const string SaveKey = "Save";
    private static string CyberStationRead() => PlayerPrefs.GetString(SaveKey, "");
    private static void CyberStationWrite(string text) { PlayerPrefs.SetString(SaveKey, text); PlayerPrefs.Save(); }
    private static void CyberStationWatch() { }
#endif

    /// Something worth keeping has happened. It's saved a moment later, so a few changes at once are written once.
    public static void Changed()
    {
        if (instance != null && instance.saveAt < 0f)
        {
            instance.saveAt = Time.unscaledTime + SaveAfterChangeSeconds;
        }
    }

    public static void SaveStation()
    {
        if (instance != null) instance.SaveNow();
    }

    private void Update()
    {
        if (saveAt >= 0f && Time.unscaledTime >= saveAt)
        {
            saveAt = -1f;
            SaveNow();
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticState()
    {
        instance = null;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null)
        {
            return;
        }

        GameObject saveManagerObject = new GameObject("SaveManager");
        instance = saveManagerObject.AddComponent<SaveManager>();
        DontDestroyOnLoad(saveManagerObject);
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }

        instance = this;
        DontDestroyOnLoad(gameObject);
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        TrainManager.OnTrainAssignmentsChanged += Changed;
        ExpansionManager.OnExpansionBuilt += Changed;
        Web.Held += SaveNow;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        TrainManager.OnTrainAssignmentsChanged -= Changed;
        ExpansionManager.OnExpansionBuilt -= Changed;
        Web.Held -= SaveNow;
    }

    private void Start()
    {
        CyberStationWatch();
        StartCoroutine(AutoSaveRoutine());
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode loadMode)
    {
        if (hasAttemptedInitialLoad || initialLoadRoutine != null)
        {
            return;
        }

        initialLoadRoutine = StartCoroutine(LoadInitialStateRoutine());
    }

    private IEnumerator LoadInitialStateRoutine()
    {
        yield return null;

        while (!AreManagersReady())
        {
            yield return null;
        }

        hasAttemptedInitialLoad = true;
        initialLoadRoutine = null;

        // A new player starts on a small station that already runs. It was bought with the money the game always started with,
        // and everything in it can be sold back for what it cost.
        GameSaveData saveData = Parse(CyberStationRead()) ?? Parse(Resources.Load<TextAsset>("Opening")?.text);
        if (saveData == null)
        {
            IsStationReady = true;
            yield break;
        }

        isApplyingSave = true;

        ApplyCoreState(saveData);
        RestoreExpansions(saveData);
        RestorePlacedBuildables(saveData);
        if (saveData.zoom > 0f && OrthographicCameraController.Instance != null)
        {
            OrthographicCameraController.Instance.View = new Vector4(saveData.viewX, saveData.viewZ, saveData.viewTurn, saveData.zoom);
        }

        Guide.Learnt = saveData.learnt;

        yield return null;

        if (BuildController.Instance != null)
        {
            BuildController.Instance.RefreshLoadedBuildables();
        }

        RestoreTrainState(saveData);

        yield return null;

        RestoreStaffState(saveData);
        RestoreLitter(saveData);
        RestoreCrowd(saveData);

        isApplyingSave = false;
        saveAt = -1f;
        Floor.Cut();
        IsStationReady = true;
    }

    private static GameSaveData Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonUtility.FromJson<GameSaveData>(json);
        }
        catch (Exception exception)
        {
            Debug.LogError($"SaveManager couldn't read the save: {exception.Message}");
            return null;
        }
    }

    private void RestoreCrowd(GameSaveData saveData)
    {
        if (saveData.crowd == null) return;

        foreach (PersonSaveData person in saveData.crowd)
        {
            PassengerManager.Instance.RestorePassenger(TrainManager.Instance.GetServiceByTrain(ResolveTrain(person.trainId)), person);
        }
    }

    private void RestoreLitter(GameSaveData saveData)
    {
        if (saveData.litter == null) return;

        CacheLitter();
        foreach (LitterSaveData piece in saveData.litter)
        {
            if (litterByName.TryGetValue(piece.kind, out GameObject prefab))
            {
                Instantiate(prefab, piece.position, Quaternion.Euler(0f, piece.turn, 0f));
            }
        }
    }

    /// Litter comes from the machines that sell it.
    private void CacheLitter()
    {
        if (litterByName.Count > 0) return;

        CacheBuildables();
        foreach (ObjectBuildable buildable in buildablesById.Values)
        {
            if (buildable.prefab == null || !buildable.prefab.TryGetComponent(out StationFacility facility)) continue;

            foreach (GameObject prefab in facility.potentialLitterPrefabs)
            {
                if (prefab != null) litterByName[prefab.name] = prefab;
            }

            if (facility is HydratingObeliskController obelisk && obelisk.puddleLitterPrefab != null)
            {
                litterByName[obelisk.puddleLitterPrefab.name] = obelisk.puddleLitterPrefab;
            }
        }
    }

    private IEnumerator AutoSaveRoutine()
    {
        while (true)
        {
            while (!CanSaveOrLoad())
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(AutoSaveIntervalSeconds);

            if (CanSaveOrLoad())
            {
                SaveNow();
            }
        }
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus)
        {
            SaveNow();
        }
    }

    private void OnApplicationQuit()
    {
        SaveNow();
    }

    [UnityEngine.Scripting.Preserve]
    public void SaveNow()
    {
        if (!CanSaveOrLoad())
        {
            return;
        }

        CyberStationWrite(JsonUtility.ToJson(CaptureCurrentState()));
    }

    public static void ResetSaveDataAndRestartScene()
    {
        if (instance == null)
        {
            CyberStationWrite("");
            ReloadActiveScene();
            return;
        }

        instance.ResetSaveDataAndRestartSceneInternal();
    }

    private void ResetSaveDataAndRestartSceneInternal()
    {
        if (initialLoadRoutine != null)
        {
            StopCoroutine(initialLoadRoutine);
            initialLoadRoutine = null;
        }

        isApplyingSave = false;
        hasAttemptedInitialLoad = false;

        saveAt = -1f;
        IsStationReady = false;
        CyberStationWrite("");
        ReloadActiveScene();
    }

    private static void ReloadActiveScene()
    {
        Scene activeScene = SceneManager.GetActiveScene();
        if (!activeScene.IsValid())
        {
            return;
        }

        if (activeScene.buildIndex >= 0)
        {
            SceneManager.LoadScene(activeScene.buildIndex);
        }
        else
        {
            SceneManager.LoadScene(activeScene.name);
        }
    }

    private bool CanSaveOrLoad()
    {
        return hasAttemptedInitialLoad &&
               !isApplyingSave &&
               AreManagersReady();
    }

    private bool AreManagersReady()
    {
        return EconomyManager.Instance != null &&
               ProgressionManager.Instance != null &&
               ExpansionManager.Instance != null &&
               GridManager.Instance != null &&
               TrainManager.Instance != null &&
               StaffManager.Instance != null &&
               PassengerManager.Instance != null;
    }

    private void ApplyCoreState(GameSaveData saveData)
    {
        EconomyManager.Instance.LoadMoney(saveData.money);
        ProgressionManager.Instance.LoadProgress(saveData.currentXp);
    }

    private void RestoreExpansions(GameSaveData saveData)
    {
        if (saveData.builtExpansionIds == null)
        {
            return;
        }

        CacheExpansions();

        for (int i = 0; i < saveData.builtExpansionIds.Count; i++)
        {
            string expansionId = saveData.builtExpansionIds[i];
            Expansion expansion = ResolveExpansion(expansionId);
            if (expansion == null)
            {
                Debug.LogWarning($"SaveManager could not find expansion '{expansionId}' while loading.");
                continue;
            }

            ExpansionManager.Instance.RestoreBuiltExpansion(expansion);
        }

        if (saveData.builtExpansionIds.Count > 0)
        {
            NavMeshManager.Instance?.BuildNavMesh();
        }
    }

    private void RestorePlacedBuildables(GameSaveData saveData)
    {
        if (saveData.placedBuildables == null)
        {
            return;
        }

        CacheBuildables();

        for (int i = 0; i < saveData.placedBuildables.Count; i++)
        {
            PlacedBuildableSaveData placedData = saveData.placedBuildables[i];
            ObjectBuildable buildable = ResolveBuildable(placedData.buildableId);
            if (buildable == null || buildable.prefab == null)
            {
                Debug.LogWarning($"SaveManager could not find buildable '{placedData.buildableId}' while loading.");
                continue;
            }

            if (!GridManager.Instance.IsAreaWithinBounds(
                    placedData.gridX,
                    placedData.gridY,
                    Mathf.Max(1, placedData.sizeX),
                    Mathf.Max(1, placedData.sizeY)))
            {
                Debug.LogWarning($"SaveManager skipped out-of-bounds buildable '{placedData.buildableId}'.");
                continue;
            }

            if (!GridManager.Instance.IsAreaFree(
                    placedData.gridX,
                    placedData.gridY,
                    Mathf.Max(1, placedData.sizeX),
                    Mathf.Max(1, placedData.sizeY)))
            {
                Debug.LogWarning($"SaveManager skipped occupied buildable '{placedData.buildableId}' at {placedData.gridX},{placedData.gridY}.");
                continue;
            }

            GameObject placedObject = Instantiate(
                buildable.prefab,
                placedData.position,
                Quaternion.Euler(0f, placedData.rotationY, 0f));

            PreviewableObject previewableObject = placedObject.GetComponent<PreviewableObject>();
            if (previewableObject != null)
            {
                previewableObject.ExitPreviewModeSilently();
            }

            PlacedBuildable placedBuildable = placedObject.GetComponent<PlacedBuildable>();
            if (placedBuildable == null)
            {
                placedBuildable = placedObject.AddComponent<PlacedBuildable>();
            }

            placedBuildable.Initialize(
                buildable,
                new Vector2Int(placedData.gridX, placedData.gridY),
                new Vector2Int(Mathf.Max(1, placedData.sizeX), Mathf.Max(1, placedData.sizeY)),
                placedData.cost);

            GridManager.Instance.OccupyArea(
                placedData.gridX,
                placedData.gridY,
                Mathf.Max(1, placedData.sizeX),
                Mathf.Max(1, placedData.sizeY));
        }
    }

    private void RestoreTrainState(GameSaveData saveData)
    {
        CacheTrains();

        if (saveData.unlockedTrainIds != null)
        {
            for (int i = 0; i < saveData.unlockedTrainIds.Count; i++)
            {
                string trainId = saveData.unlockedTrainIds[i];
                Train train = ResolveTrain(trainId);
                if (train == null)
                {
                    Debug.LogWarning($"SaveManager could not find train '{trainId}' while loading.");
                    continue;
                }

                TrainManager.Instance.RestoreUnlockedTrain(train);
            }
        }

        if (saveData.trainAssignments == null)
        {
            return;
        }

        for (int i = 0; i < saveData.trainAssignments.Count; i++)
        {
            TrainAssignmentSaveData assignmentData = saveData.trainAssignments[i];
            Train train = ResolveTrain(assignmentData.trainId);
            PlatformController platform = TrainManager.Instance.GetPlatformByNumber(assignmentData.platformNumber);

            if (train == null)
            {
                Debug.LogWarning($"SaveManager could not find assigned train '{assignmentData.trainId}'.");
                continue;
            }

            if (platform == null)
            {
                Debug.LogWarning(
                    $"SaveManager could not find platform {assignmentData.platformNumber} for train '{assignmentData.trainId}'.");
                continue;
            }

            TrainManager.Instance.AssignTrainToPlatformSlot(train, platform, assignmentData.slotIndex);
        }

        if (saveData.platforms == null) return;

        foreach (PlatformSaveData saved in saveData.platforms)
        {
            TrainManager.Instance.GetPlatformByNumber(saved.platformNumber)?.Restore(saved.timer, saved.nextSlot, saved.slotOnTrack, saved.distance);
        }
    }

    private void RestoreStaffState(GameSaveData saveData)
    {
        if (saveData.hiredStaff == null)
        {
            return;
        }

        CacheStaff();

        for (int i = 0; i < saveData.hiredStaff.Count; i++)
        {
            StaffSaveData staffData = saveData.hiredStaff[i];
            StaffMember staffType = ResolveStaff(staffData.staffId);
            if (staffType == null)
            {
                Debug.LogWarning($"SaveManager could not find staff '{staffData.staffId}' while loading.");
                continue;
            }

            StaffManager.Instance.RestoreHiredStaff(
                staffType,
                staffData.position,
                Quaternion.Euler(0f, staffData.rotationY, 0f));
        }
    }

    private GameSaveData CaptureCurrentState()
    {
        GameSaveData saveData = new GameSaveData
        {
            money = EconomyManager.Instance.money,
            currentXp = ProgressionManager.Instance.CurrentXp,
            learnt = Guide.Learnt
        };

        if (OrthographicCameraController.Instance != null)
        {
            Vector4 view = OrthographicCameraController.Instance.View;
            saveData.viewX = view.x;
            saveData.viewZ = view.y;
            saveData.viewTurn = Mathf.Repeat(view.z, 360f);
            saveData.zoom = view.w;
        }

        PassengerManager.Instance.CaptureCrowd(saveData.crowd);

        if (JanitorCoordinator.Instance != null)
        {
            foreach (Litter piece in JanitorCoordinator.Instance.allLitter)
            {
                if (piece == null) continue;
                saveData.litter.Add(new LitterSaveData
                {
                    kind = piece.name.Replace("(Clone)", ""),
                    position = piece.transform.position,
                    turn = piece.transform.eulerAngles.y
                });
            }
        }

        for (int i = 0; i < ExpansionManager.Instance.builtExpansions.Count; i++)
        {
            Expansion expansion = ExpansionManager.Instance.builtExpansions[i];
            if (expansion != null)
            {
                saveData.builtExpansionIds.Add(expansion.name);
            }
        }

        PlacedBuildable[] placedBuildables = FindObjectsByType<PlacedBuildable>(FindObjectsSortMode.None);
        for (int i = 0; i < placedBuildables.Length; i++)
        {
            PlacedBuildable placedBuildable = placedBuildables[i];
            if (placedBuildable == null ||
                !placedBuildable.IsRuntimePlaced ||
                placedBuildable.BuildableData == null)
            {
                continue;
            }

            saveData.placedBuildables.Add(new PlacedBuildableSaveData
            {
                buildableId = placedBuildable.BuildableData.name,
                gridX = placedBuildable.gridPos.x,
                gridY = placedBuildable.gridPos.y,
                sizeX = placedBuildable.size.x,
                sizeY = placedBuildable.size.y,
                cost = placedBuildable.cost,
                position = placedBuildable.transform.position,
                rotationY = placedBuildable.transform.eulerAngles.y
            });
        }

        for (int i = 0; i < TrainManager.Instance.unlockedTrains.Count; i++)
        {
            Train train = TrainManager.Instance.unlockedTrains[i];
            if (train != null)
            {
                saveData.unlockedTrainIds.Add(train.name);
            }
        }

        for (int i = 0; i < TrainManager.Instance.activePlatforms.Count; i++)
        {
            PlatformController platform = TrainManager.Instance.activePlatforms[i];
            if (platform == null)
            {
                continue;
            }

            AddTrainAssignment(saveData.trainAssignments, platform.trainInSlot1, platform.platformNumber, 1);
            AddTrainAssignment(saveData.trainAssignments, platform.trainInSlot2, platform.platformNumber, 2);

            PlatformSaveData saved = new PlatformSaveData
            {
                platformNumber = platform.platformNumber,
                timer = platform.SpawnTimer,
                nextSlot = platform.NextSlot
            };
            foreach (TrainService service in TrainManager.Instance.activeTrainServices)
            {
                if (service.assignedPlatform != platform || service.physicalTrainInstance == null) continue;
                saved.slotOnTrack = service.trainData == platform.trainInSlot2 ? 2 : 1;
                saved.distance = service.physicalTrainInstance.DistanceToGo;
            }
            saveData.platforms.Add(saved);
        }

        for (int i = 0; i < StaffManager.Instance.hiredStaff.Count; i++)
        {
            Staff staff = StaffManager.Instance.hiredStaff[i];
            if (staff == null || staff.staffType == null)
            {
                continue;
            }

            saveData.hiredStaff.Add(new StaffSaveData
            {
                staffId = staff.staffType.name,
                position = staff.transform.position,
                rotationY = staff.transform.eulerAngles.y
            });
        }

        return saveData;
    }

    private void AddTrainAssignment(List<TrainAssignmentSaveData> assignments, Train train, int platformNumber, int slotIndex)
    {
        if (assignments == null || train == null)
        {
            return;
        }

        assignments.Add(new TrainAssignmentSaveData
        {
            trainId = train.name,
            platformNumber = platformNumber,
            slotIndex = slotIndex
        });
    }

    private void CacheBuildables()
    {
        if (buildablesById.Count > 0)
        {
            return;
        }

        ObjectBuildable[] buildables = Resources.LoadAll<ObjectBuildable>("BuildItems");
        for (int i = 0; i < buildables.Length; i++)
        {
            ObjectBuildable buildable = buildables[i];
            if (buildable != null && !string.IsNullOrEmpty(buildable.name))
            {
                buildablesById[buildable.name] = buildable;
            }
        }
    }

    private void CacheExpansions()
    {
        if (expansionsById.Count > 0)
        {
            return;
        }

        Expansion[] expansions = Resources.LoadAll<Expansion>("Expansions");
        for (int i = 0; i < expansions.Length; i++)
        {
            Expansion expansion = expansions[i];
            if (expansion != null && !string.IsNullOrEmpty(expansion.name))
            {
                expansionsById[expansion.name] = expansion;
            }
        }
    }

    private void CacheTrains()
    {
        if (trainsById.Count > 0)
        {
            return;
        }

        Train[] trains = Resources.LoadAll<Train>("Trains");
        for (int i = 0; i < trains.Length; i++)
        {
            Train train = trains[i];
            if (train != null && !string.IsNullOrEmpty(train.name))
            {
                trainsById[train.name] = train;
            }
        }
    }

    private void CacheStaff()
    {
        if (staffById.Count > 0)
        {
            return;
        }

        StaffMember[] staffMembers = Resources.LoadAll<StaffMember>("Staff");
        for (int i = 0; i < staffMembers.Length; i++)
        {
            StaffMember staffMember = staffMembers[i];
            if (staffMember != null && !string.IsNullOrEmpty(staffMember.name))
            {
                staffById[staffMember.name] = staffMember;
            }
        }
    }

    private ObjectBuildable ResolveBuildable(string buildableId)
    {
        if (string.IsNullOrEmpty(buildableId))
        {
            return null;
        }

        CacheBuildables();
        buildablesById.TryGetValue(buildableId, out ObjectBuildable buildable);
        return buildable;
    }

    private Expansion ResolveExpansion(string expansionId)
    {
        if (string.IsNullOrEmpty(expansionId))
        {
            return null;
        }

        CacheExpansions();
        expansionsById.TryGetValue(expansionId, out Expansion expansion);
        return expansion;
    }

    private Train ResolveTrain(string trainId)
    {
        if (string.IsNullOrEmpty(trainId))
        {
            return null;
        }

        CacheTrains();
        trainsById.TryGetValue(trainId, out Train train);
        return train;
    }

    private StaffMember ResolveStaff(string staffId)
    {
        if (string.IsNullOrEmpty(staffId))
        {
            return null;
        }

        CacheStaff();
        staffById.TryGetValue(staffId, out StaffMember staffMember);
        return staffMember;
    }

    [Serializable]
    private class GameSaveData
    {
        public int money;
        public int currentXp;
        public List<string> builtExpansionIds = new List<string>();
        public List<PlacedBuildableSaveData> placedBuildables = new List<PlacedBuildableSaveData>();
        public List<string> unlockedTrainIds = new List<string>();
        public List<TrainAssignmentSaveData> trainAssignments = new List<TrainAssignmentSaveData>();
        public List<StaffSaveData> hiredStaff = new List<StaffSaveData>();
        public List<PlatformSaveData> platforms = new List<PlatformSaveData>();
        public List<PersonSaveData> crowd = new List<PersonSaveData>();
        public List<LitterSaveData> litter = new List<LitterSaveData>();
        public float viewX, viewZ, viewTurn, zoom;
        public int learnt;
    }

    [Serializable]
    private class PlatformSaveData
    {
        public int platformNumber;
        public float timer;
        public int nextSlot;
        public int slotOnTrack;
        public float distance;
    }

    [Serializable]
    private class LitterSaveData
    {
        public string kind;
        public Vector3 position;
        public float turn;
    }

    [Serializable]
    private class PlacedBuildableSaveData
    {
        public string buildableId;
        public int gridX;
        public int gridY;
        public int sizeX;
        public int sizeY;
        public int cost;
        public Vector3 position;
        public float rotationY;
    }

    [Serializable]
    private class TrainAssignmentSaveData
    {
        public string trainId;
        public int platformNumber;
        public int slotIndex;
    }

    [Serializable]
    private class StaffSaveData
    {
        public string staffId;
        public Vector3 position;
        public float rotationY;
    }
}

[Serializable]
public class PersonSaveData
{
    public string trainId;
    public float x, z, turn;
    public bool onPlatform, hasTicket, evader, hunger, thirst, energy, hygiene;
}
