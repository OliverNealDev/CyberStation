using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

public class PassengerManager : MonoBehaviour
{
    public static PassengerManager Instance;
    private const int CaughtEvaderFineAmount = 25;
    
    public List<Passenger> activePassengers = new List<Passenger>();
    [SerializeField] private GameObject passengerPrefab;

    private List<Vector3> passengerSpawnPoints = new List<Vector3>();
    
    public List<MaterializerController> materializers = new List<MaterializerController>();

    [Header("Evading")] public int ticketEvaderChance;

    [Header("Littering")]
    [Min(0f)] public float litterCheckInterval = 8f;
    public int litterPassengerSampleCount = 3;
    [Tooltip("Chance that one passenger from the sampled group drops litter this check.")]
    [Range(0f, 1f)] public float litterDropChancePerSample = 0.2f;

    [Header("Litter Placement")]
    [Min(0f)] public float litterOverlapDistance = 0.8f;

    [Range(0f, 1f)] public float disembarkingFacilityUsageChance = 0.2f;

    [Header("Fallback Need Profile")]
    [Tooltip("Used only when a passenger is rolled without a train profile. Set to 0 to disable a need.")]
    [Range(0f, 1f)] public float hungerNeedChance = 0.4f;
    [Tooltip("Used only when a passenger is rolled without a train profile. Set to 0 to disable a need.")]
    [Range(0f, 1f)] public float thirstNeedChance = 0.4f;
    [Tooltip("Used only when a passenger is rolled without a train profile. Set to 0 to disable a need.")]
    [Range(0f, 1f)] public float energyNeedChance = 0.15f;
    [Tooltip("Used only when a passenger is rolled without a train profile. Set to 0 to disable a need.")]
    [Range(0f, 1f)] public float hygieneNeedChance = 0.2f;

    [Header("Need Warning UI")]
    [SerializeField] private GameObject needIconPrefab;
    [SerializeField] private Sprite failedNeedOverlaySprite;
    [SerializeField] private Sprite ticketNeedSprite;
    [SerializeField] private Sprite thirstNeedSprite;
    [SerializeField] private Sprite hungerNeedSprite;
    [SerializeField] private Sprite hygieneNeedSprite;
    [SerializeField] private Sprite energyNeedSprite;
    [SerializeField] private Color ticketNeedColor = new Color(1f, 0.88f, 0.26f);
    [SerializeField] private Color thirstNeedColor = new Color(0.22f, 0.67f, 1f);
    [SerializeField] private Color hungerNeedColor = new Color(0.88f, 0.53f, 0.2f);
    [SerializeField] private Color hygieneNeedColor = new Color(0.54f, 0.87f, 0.64f);
    [SerializeField] private Color energyNeedColor = new Color(1f, 1f, 0f);
    [Min(0f)] public float blockedNeedPassiveDuration = 20f;
    [Min(0f)] public float blockedNeedUrgentDuration = 20f;
    public Vector3 needIconWorldOffset = new Vector3(0f, 5.5f, 0f);

    [Header("Blocked Need Movement")]
    [Min(0f)] public float blockedNeedWanderRadius = 4f;
    [Min(0f)] public float blockedNeedWanderIntervalMin = 1.5f;
    [Min(0f)] public float blockedNeedWanderIntervalMax = 3.5f;

    [Header("Service Queue Tolerance")]
    [Min(0f)] public float serviceQueueTolerance = 45f;

    [Header("Service Queue Retargeting")]
    [Min(0f)] public float serviceTransferMinimumTimeSavings = 4f;

    private const float BlockedNeedCheckInterval = 1f;
    private const float FallbackPassengerWalkSpeed = 3.5f;
    private Sprite runtimeTicketNeedSprite;
    private float tickLength = 0.1f; 
    private float tickTimer;
    private float litterCheckTimer;
    private NavMeshPath facilityRoutePath;
    
    void Awake()
    {
        Instance = this;
        facilityRoutePath = new NavMeshPath();
    }

    void OnEnable()
    {
        ExpansionManager.OnExpansionBuilt += UpdatePassengerEntrances;
    }

    void OnDisable()
    {
        ExpansionManager.OnExpansionBuilt -= UpdatePassengerEntrances;
    }
    
    void Start()
    {
        UpdatePassengerEntrances();
    }
    
    public void RegisterMaterializer(MaterializerController mat)
    {
        if (!materializers.Contains(mat))
        {
            materializers.Add(mat);
        }
    }

    public void DeregisterMaterializer(MaterializerController mat)
    {
        if (materializers.Contains(mat))
        {
            materializers.Remove(mat);
        }
    }

    public bool HasMaterializer()
    {
        return materializers.Count > 0;
    }
    
    void Update()
    {
        // Everyone still decides ten times a second, but not all in the same frame.
        int due = Mathf.Min(activePassengers.Count, Mathf.FloorToInt(tickTimer += activePassengers.Count * Time.deltaTime / tickLength));
        tickTimer = Mathf.Min(tickTimer - due, 1f);
        for (; due > 0 && activePassengers.Count > 0; due--)
        {
            nextToDecide = nextToDecide <= 0 || nextToDecide > activePassengers.Count ? activePassengers.Count - 1 : nextToDecide - 1;
            LogicUpdate(nextToDecide);
        }

        UpdatePassengerFacing();
        UpdateLitterChecks();

    }
    
    private int nextToDecide;

    void LogicUpdate(int i)
    {
        Passenger passenger = activePassengers[i];
        Decide(passenger);
        if (IsActivePassenger(passenger))
        {
            passenger.isLooking = TryGetFacingTarget(passenger, out passenger.lookAt);
        }
    }

    void Decide(Passenger passenger)
    {
        if (passenger.navAgent == null || !passenger.navAgent.isActiveAndEnabled) return;

        switch (passenger.currentSubState)
        {
            case Passenger.passengerSubStates.Idle:
                DecideNextAction(passenger);

                if (!IsActivePassenger(passenger))
                {
                    return;
                }
                break;
            
            case Passenger.passengerSubStates.MovingToTarget:
                if (passenger.currentSpecialTarget != Passenger.passengerSpecialTargets.None)
                {
                    if (HasReachedTarget(passenger)) 
                    {
                        switch (passenger.currentSpecialTarget)
                        {
                            case Passenger.passengerSpecialTargets.Platform:
                                passenger.currentMasterState = Passenger.passengerMasterStates.OnPlatform;
                                passenger.currentSubState = Passenger.passengerSubStates.Idle;
                                
                                if (passenger.assignedTrainService.physicalTrainInstance != null && 
                                    passenger.assignedTrainService.physicalTrainInstance.IsAtStation())
                                {
                                    SendPassengerToTrainDoor(passenger, passenger.assignedTrainService);
                                }
                                break;
                            case Passenger.passengerSpecialTargets.TrainDoor:
                                UnregisterPassenger(passenger);
                                break;
                            case Passenger.passengerSpecialTargets.Exit:
                                passenger.navAgent.enabled = false;
                                passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
                                
                                MaterializeAnimator animator = passenger.GetComponent<MaterializeAnimator>();
                                if (animator != null)
                                {
                                    animator.Dematerialize(() => 
                                    {
                                        UnregisterPassenger(passenger);
                                    });
                                }
                                else
                                {
                                    UnregisterPassenger(passenger);
                                }
                                break;
                            case Passenger.passengerSpecialTargets.BlockedNeedWander:
                                passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
                                passenger.currentSubState = Passenger.passengerSubStates.Idle;
                                break;
                        }
                    }
                    else if (passenger.currentSpecialTarget == Passenger.passengerSpecialTargets.Exit)
                    {
                        if (!passenger.navAgent.pathPending && !passenger.navAgent.hasPath)
                        {
                            UnregisterPassenger(passenger);
                        }
                    }
                    break; 
                }
                
                if (passenger.currentTarget == null) 
                {
                    DecideNextAction(passenger);

                    if (!IsActivePassenger(passenger))
                    {
                        return;
                    }
                }
                else
                {
                    UpdateQueuePosition(passenger);
                    
                    if (passenger.currentTarget != null)
                    {
                        Vector3 myQueueSpot = passenger.currentTarget.GetQueuePositionFor(passenger);
                        if (Vector3.Distance(passenger.navAgent.destination, myQueueSpot) > 0.5f)
                        {
                            passenger.navAgent.SetDestination(myQueueSpot);
                        }
                    }

                    if (HasReachedTarget(passenger))
                    {
                        if (passenger.currentTarget != null)
                        {
                            int queueIndex = passenger.currentTarget.PeopleOnWay.IndexOf(passenger);
                            if (queueIndex == 0 && passenger.currentTarget.IsAvailable)
                            {
                                passenger.currentTarget.ProcessInteraction(passenger);
                                
                                if (passenger != null && passenger.gameObject != null)
                                {
                                    passenger.currentSubState = Passenger.passengerSubStates.InteractingWithSomething;
                                }
                            }
                        }
                    }
                }
                break;
            
            case Passenger.passengerSubStates.InteractingWithSomething:
                if (passenger.currentTarget == null)
                {
                    passenger.currentSubState = Passenger.passengerSubStates.Idle;
                    passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
                    break;
                }

                UpdateQueuePosition(passenger);
                break;
        }

        if (!IsActivePassenger(passenger))
        {
            return;
        }
        
        if (passenger.navAgent.isOnOffMeshLink && passenger.currentSubState != Passenger.passengerSubStates.InteractingWithSomething)
        {
            StartCoroutine(TraverseBarrierSmoothly(passenger));
        }
    }
    
    public List<Passenger> GetUncheckedPlatformPassengers()
    {
        List<Passenger> uncheckedPassengers = new List<Passenger>();
        
        foreach (Passenger p in activePassengers) 
        {
            if (CanSecurityInspectPassenger(p))
            {
                uncheckedPassengers.Add(p);
            }
        }
        
        return uncheckedPassengers;
    }

    public bool CanSecurityInspectPassenger(Passenger passenger)
    {
        if (passenger == null ||
            passenger.currentMasterState != Passenger.passengerMasterStates.OnPlatform ||
            passenger.hasBeenInspected)
        {
            return false;
        }

        if (passenger.currentSpecialTarget == Passenger.passengerSpecialTargets.Platform)
        {
            return false;
        }

        return !(passenger.currentTarget is TrainDoorController);
    }
    
    private System.Collections.IEnumerator TraverseBarrierSmoothly(Passenger passenger)
    {
        passenger.currentSubState = Passenger.passengerSubStates.InteractingWithSomething;

        UnityEngine.AI.OffMeshLinkData linkData = passenger.navAgent.currentOffMeshLinkData;
        Vector3 startPos = passenger.transform.position;
        Vector3 endPos = linkData.endPos + Vector3.up * passenger.navAgent.baseOffset;

        float distance = Vector3.Distance(startPos, endPos);
        float duration = distance / passenger.navAgent.speed;
        float timer = 0f;

        while (timer < duration)
        {
            if (passenger == null) yield break;

            passenger.transform.position = Vector3.Lerp(startPos, endPos, timer / duration);
            timer += Time.deltaTime;
            yield return null;
        }

        passenger.transform.position = endPos;
        passenger.navAgent.CompleteOffMeshLink();
        passenger.currentSubState = Passenger.passengerSubStates.MovingToTarget;
    }

    public void UpdatePassengerEntrances()
    {
        passengerSpawnPoints.Clear();
        GameObject[] spawnObjects = GameObject.FindGameObjectsWithTag("PassengerSpawnPoint");
        
        foreach (GameObject obj in spawnObjects)
        {
            passengerSpawnPoints.Add(obj.transform.position);
        }
        
        if (passengerSpawnPoints.Count == 0)
        {
            passengerSpawnPoints.Add(Vector3.zero);
        }
    }
    
    public Vector3 GetRandomSpawnPoint()
    {
        if (materializers.Count > 0)
        {
            MaterializerController mat = materializers[Random.Range(0, materializers.Count)];
            return mat.GetRandomPointOnPad();
        }

        if (passengerSpawnPoints.Count == 0) return Vector3.zero;
        return passengerSpawnPoints[Random.Range(0, passengerSpawnPoints.Count)];
    }

    private static Vector3 GetAgentAlignedTransformPosition(NavMeshAgent agent, Vector3 navMeshPosition)
    {
        return agent != null ? navMeshPosition + (Vector3.up * agent.baseOffset) : navMeshPosition;
    }

    private static void SetPassengerTransformFromNavMeshPosition(Passenger passenger, Vector3 navMeshPosition)
    {
        if (passenger == null)
        {
            return;
        }

        passenger.transform.position = GetAgentAlignedTransformPosition(passenger.navAgent, navMeshPosition);
    }

    private bool EnablePassengerNavAgentAtCurrentPosition(Passenger passenger, float sampleDistance = 4f)
    {
        if (passenger == null || passenger.navAgent == null)
        {
            return false;
        }

        if (!passenger.navAgent.enabled)
        {
            passenger.navAgent.enabled = true;
        }

        Vector3 desiredNavMeshPosition = passenger.transform.position - (Vector3.up * passenger.navAgent.baseOffset);
        if (!NavMesh.SamplePosition(desiredNavMeshPosition, out NavMeshHit hit, sampleDistance, NavMesh.AllAreas))
        {
            return passenger.navAgent.isOnNavMesh;
        }

        return passenger.navAgent.Warp(hit.position);
    }
    
    void DecideNextAction(Passenger passenger)
    {
        if (passenger.currentTarget != null)
        {
            passenger.currentTarget.RemovePerson(passenger);
            passenger.currentTarget = null;
        }
        passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;

        passenger.currentSubState = Passenger.passengerSubStates.Idle;
        if (passenger.navAgent != null && passenger.navAgent.isOnNavMesh)
        {
            passenger.navAgent.ResetPath();
        }

        if (passenger.assignedTrainService == null || !TrainManager.Instance.activeTrainServices.Contains(passenger.assignedTrainService))
        {
            if (passenger.shouldUseFacilitiesBeforeExit)
            {
                HandleDisembarkingPassengerNeeds(passenger);
                return;
            }

            ClearBlockedNeed(passenger);
            passenger.assignedTrainService = null;
            LeaveStation(passenger);
            return;
        }

        if (passenger.currentMasterState == Passenger.passengerMasterStates.InStation)
        {
            if (!passenger.hasTicket && !passenger.isTicketEvader)
            {
                Passenger.NeedType ticketNeed = Passenger.NeedType.Ticket;

                if (passenger.blockedNeed == ticketNeed &&
                    passenger.blockedNeedFailureStage > 0 &&
                    Time.time < passenger.nextBlockedNeedCheckTime)
                {
                    TryWanderWhileBlocked(passenger);
                    return;
                }

                if (TrySendPassengerToNeedFacility(passenger, ticketNeed))
                {
                    ClearBlockedNeed(passenger, true);
                    return;
                }

                HandleBlockedNeed(passenger, ticketNeed);
                return;
            }
            
            if (!passenger.hasTicket && passenger.isTicketEvader)
            {
                MoveToPlatformPosition(passenger);
                return;
            }

            if (passenger.hasGivenUpNeed)
            {
                MoveToPlatformPosition(passenger, true);
                return;
            }

            while (true)
            {
                Passenger.NeedType nextNeed = passenger.GetNextNeed();
                
                if (nextNeed == Passenger.NeedType.None)
                {
                    ClearBlockedNeed(passenger);
                    break;
                }

                if (passenger.blockedNeed == nextNeed &&
                    passenger.blockedNeedFailureStage > 0 &&
                    Time.time < passenger.nextBlockedNeedCheckTime)
                {
                    TryWanderWhileBlocked(passenger);
                    return;
                }

                if (TrySendPassengerToNeedFacility(passenger, nextNeed))
                {
                    ClearBlockedNeed(passenger, true);
                    return; 
                }

                HandleBlockedNeed(passenger, nextNeed);
                return;
            }

            MoveToPlatformPosition(passenger);
        }
        else if (passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform)
        {
            if (passenger.assignedTrainService.physicalTrainInstance != null && 
                passenger.assignedTrainService.physicalTrainInstance.IsAtStation())
            {
                SendPassengerToTrainDoor(passenger, passenger.assignedTrainService);
            }
        }
    }

    private void UpdatePassengerFacing()
    {
        for (int i = 0; i < activePassengers.Count; i++)
        {
            Passenger passenger = activePassengers[i];
            if (passenger.isLooking)
            {
                passenger.FaceTarget(passenger.lookAt, passenger.InteractionTurnSpeedDegreesPerSecond);
            }
        }
    }

    private bool TryGetFacingTarget(Passenger passenger, out Vector3 targetPosition)
    {
        targetPosition = default;

        if (!IsActivePassenger(passenger))
        {
            return false;
        }

        if (passenger.currentTarget != null)
        {
            bool shouldFaceQueueTarget =
                passenger.currentSubState == Passenger.passengerSubStates.InteractingWithSomething ||
                (passenger.currentSubState == Passenger.passengerSubStates.MovingToTarget && CanUseNavAgent(passenger) && HasReachedTarget(passenger));

            if (shouldFaceQueueTarget)
            {
                targetPosition = passenger.currentTarget.transform.position;
                return true;
            }
        }

        if (passenger.currentTarget == null &&
            passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform &&
            passenger.currentSubState != Passenger.passengerSubStates.MovingToTarget &&
            passenger.currentSpecialTarget != Passenger.passengerSpecialTargets.Platform &&
            passenger.assignedTrainService != null &&
            passenger.assignedTrainService.assignedPlatform != null)
        {
            targetPosition = passenger.assignedTrainService.assignedPlatform.GetPassengerWaitingLookTarget(passenger.transform.position);
            return true;
        }

        return false;
    }

    private void HandleDisembarkingPassengerNeeds(Passenger passenger)
    {
        if (passenger == null)
        {
            return;
        }

        if (passenger.hasFailedNeed || passenger.hasGivenUpNeed)
        {
            passenger.shouldUseFacilitiesBeforeExit = false;
            LeaveStation(passenger, passenger.hasFailedNeed);
            return;
        }

        while (true)
        {
            Passenger.NeedType nextNeed = passenger.GetNextNeed();

            if (nextNeed == Passenger.NeedType.None)
            {
                passenger.shouldUseFacilitiesBeforeExit = false;
                ClearBlockedNeed(passenger);
                LeaveStation(passenger);
                return;
            }

            if (passenger.blockedNeed == nextNeed &&
                passenger.blockedNeedFailureStage > 0 &&
                Time.time < passenger.nextBlockedNeedCheckTime)
            {
                TryWanderWhileBlocked(passenger);
                return;
            }

            if (TrySendPassengerToNeedFacility(passenger, nextNeed))
            {
                ClearBlockedNeed(passenger, true);
                return;
            }

            HandleBlockedNeed(passenger, nextNeed);
            return;
        }
    }

    public void AddPotentialLitterToPassenger(Passenger passenger, IList<GameObject> litterOptions)
    {
        if (passenger == null || litterOptions == null || litterOptions.Count == 0)
        {
            return;
        }

        GameObject litterPrefab = GetRandomLitterPrefabOption(litterOptions);
        if (litterPrefab != null)
        {
            passenger.potentialLitterables.Add(litterPrefab);
        }
    }

    public bool TrySpawnPlacedLitter(GameObject litterPrefab, Vector3 origin)
    {
        return TrySpawnLitter(litterPrefab, origin);
    }

    private void UpdateLitterChecks()
    {
        if (litterCheckInterval <= 0f)
        {
            litterCheckTimer = 0f;
            return;
        }

        litterCheckTimer += Time.deltaTime;
        if (litterCheckTimer < litterCheckInterval)
        {
            return;
        }

        litterCheckTimer -= litterCheckInterval;
        TrySamplePassengersForLitter();
    }

    private void TrySamplePassengersForLitter()
    {
        if (litterPassengerSampleCount <= 0 || litterDropChancePerSample <= 0f)
        {
            return;
        }

        List<Passenger> litterCandidates = GetLitterCandidates();
        if (litterCandidates.Count == 0)
        {
            return;
        }

        int sampleCount = Mathf.Min(litterPassengerSampleCount, litterCandidates.Count);
        List<Passenger> sampledPassengers = new List<Passenger>(sampleCount);
        for (int i = 0; i < sampleCount; i++)
        {
            int selectedIndex = Random.Range(0, litterCandidates.Count);
            Passenger passenger = litterCandidates[selectedIndex];
            litterCandidates.RemoveAt(selectedIndex);
            if (passenger != null)
            {
                sampledPassengers.Add(passenger);
            }
        }

        if (sampledPassengers.Count == 0 || Random.value > litterDropChancePerSample)
        {
            return;
        }

        // Sample count widens the pool of eligible passengers without multiplying the total
        // number of litter drops the station can generate in a single check.
        while (sampledPassengers.Count > 0)
        {
            int selectedIndex = Random.Range(0, sampledPassengers.Count);
            Passenger passenger = sampledPassengers[selectedIndex];
            sampledPassengers.RemoveAt(selectedIndex);

            if (TryDropRandomLitterFromPassenger(passenger))
            {
                return;
            }
        }
    }

    private GameObject GetRandomLitterPrefabOption(IList<GameObject> litterOptions)
    {
        if (litterOptions == null || litterOptions.Count == 0)
        {
            return null;
        }

        int startIndex = Random.Range(0, litterOptions.Count);
        for (int offset = 0; offset < litterOptions.Count; offset++)
        {
            int candidateIndex = (startIndex + offset) % litterOptions.Count;
            GameObject litterPrefab = litterOptions[candidateIndex];
            if (litterPrefab != null)
            {
                return litterPrefab;
            }
        }

        return null;
    }

    private List<Passenger> GetLitterCandidates()
    {
        List<Passenger> litterCandidates = new List<Passenger>();

        for (int i = 0; i < activePassengers.Count; i++)
        {
            Passenger passenger = activePassengers[i];
            if (passenger == null || !passenger.HasPotentialLitter())
            {
                continue;
            }

            if (passenger.currentSubState == Passenger.passengerSubStates.InteractingWithSomething)
            {
                continue;
            }

            litterCandidates.Add(passenger);
        }

        return litterCandidates;
    }

    private bool TryDropRandomLitterFromPassenger(Passenger passenger)
    {
        if (passenger == null || !passenger.HasPotentialLitter())
        {
            return false;
        }

        int litterIndex = GetRandomPotentialLitterIndex(passenger.potentialLitterables);
        if (litterIndex < 0)
        {
            return false;
        }

        GameObject litterPrefab = passenger.potentialLitterables[litterIndex];
        if (!TrySpawnLitter(litterPrefab, passenger.transform.position))
        {
            return false;
        }

        passenger.potentialLitterables.RemoveAt(litterIndex);
        return true;
    }

    private int GetRandomPotentialLitterIndex(List<GameObject> litterOptions)
    {
        if (litterOptions == null || litterOptions.Count == 0)
        {
            return -1;
        }

        int attemptsRemaining = litterOptions.Count;
        while (attemptsRemaining > 0 && litterOptions.Count > 0)
        {
            int candidateIndex = Random.Range(0, litterOptions.Count);
            if (litterOptions[candidateIndex] != null)
            {
                return candidateIndex;
            }

            litterOptions.RemoveAt(candidateIndex);
            attemptsRemaining--;
        }

        return -1;
    }

    private bool TrySpawnLitter(GameObject litterPrefab, Vector3 origin)
    {
        if (litterPrefab == null || !TryGetLitterSpawnPosition(origin, out Vector3 litterPosition))
        {
            return false;
        }

        StartCoroutine(SpawnLitterRoutine(litterPrefab, litterPosition));
        return true;
    }

    private bool TryGetLitterSpawnPosition(Vector3 origin, out Vector3 litterPosition)
    {
        const string buildableFloorTag = "BuildableFlooring";
        const float litterRayStartHeight = 4f;
        const float litterRayDistance = 12f;

        int groundLayer = LayerMask.NameToLayer("groundLayer");
        if (groundLayer < 0)
        {
            litterPosition = default;
            return false;
        }

        int groundLayerMask = 1 << groundLayer;
        Vector3 rayStart = origin + (Vector3.up * litterRayStartHeight);
        if (!Physics.Raycast(rayStart, Vector3.down, out RaycastHit hit, litterRayDistance, groundLayerMask))
        {
            litterPosition = default;
            return false;
        }

        if (hit.collider == null || hit.collider.isTrigger || !hit.collider.CompareTag(buildableFloorTag))
        {
            litterPosition = default;
            return false;
        }

        Vector3 candidatePosition = hit.point + (Vector3.up * 0.02f);
        if (!IsLitterPositionAvailable(candidatePosition))
        {
            litterPosition = default;
            return false;
        }

        litterPosition = candidatePosition;
        return true;
    }

    private bool IsLitterPositionAvailable(Vector3 candidatePosition)
    {
        float overlapDistance = Mathf.Max(0f, litterOverlapDistance);
        if (overlapDistance <= 0f)
        {
            return true;
        }

        float overlapDistanceSqr = overlapDistance * overlapDistance;
        Litter[] activeLitter = FindObjectsByType<Litter>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);

        for (int i = 0; i < activeLitter.Length; i++)
        {
            Litter litter = activeLitter[i];
            if (litter == null)
            {
                continue;
            }

            Vector3 flatOffset = litter.transform.position - candidatePosition;
            flatOffset.y = 0f;
            if (flatOffset.sqrMagnitude < overlapDistanceSqr)
            {
                return false;
            }
        }

        return true;
    }

    private System.Collections.IEnumerator SpawnLitterRoutine(GameObject litterPrefab, Vector3 litterPosition)
    {
        const float spawnDuration = 0.2f;
        float elapsed = 0f;

        GameObject litterObject = Instantiate(
            litterPrefab,
            litterPosition,
            Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));

        Vector3 targetScale = litterObject.transform.localScale;
        litterObject.transform.localScale = Vector3.zero;

        while (elapsed < spawnDuration)
        {
            if (litterObject == null)
            {
                yield break;
            }

            float t = elapsed / spawnDuration;
            float smoothT = t * t * (3f - 2f * t);
            litterObject.transform.localScale = Vector3.Lerp(Vector3.zero, targetScale, smoothT);

            elapsed += Time.deltaTime;
            yield return null;
        }

        if (litterObject != null)
        {
            litterObject.transform.localScale = targetScale;
        }
    }
    
    private void LeaveStation(Passenger passenger, bool preserveNeedFailureState = false)
    {
        passenger.shouldUseFacilitiesBeforeExit = false;

        if (!preserveNeedFailureState)
        {
            ClearBlockedNeed(passenger);
        }

        if (!CanUseNavAgent(passenger))
        {
            UnregisterPassenger(passenger);
            return; 
        }
        
        UnassignTarget(passenger);
        
        Vector3 exitPosition = GetRandomSpawnPoint();
        
        passenger.navAgent.SetDestination(exitPosition);
        passenger.currentSubState = Passenger.passengerSubStates.MovingToTarget;
        passenger.navAgent.stoppingDistance = 0.5f;

        passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.Exit;
        passenger.currentMasterState = Passenger.passengerMasterStates.InStation;
    }
    
    private void UnassignTarget(Passenger passenger)
    {
        if (passenger.currentTarget != null)
        {
            passenger.currentTarget.RemovePerson(passenger);
            passenger.currentTarget = null;
        }

        if (passenger.currentSpecialTarget == Passenger.passengerSpecialTargets.TrainDoor)
        {
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
        }
        
        if (CanUseNavAgent(passenger))
        {
            passenger.navAgent.ResetPath();
        }
    }

    private bool PreparePassengerForPlatformRedirect(Passenger passenger)
    {
        if (passenger == null || passenger.navAgent == null)
        {
            return false;
        }

        if (!passenger.navAgent.enabled)
        {
            passenger.navAgent.enabled = true;
        }

        if (!passenger.navAgent.isOnNavMesh)
        {
            if (!NavMesh.SamplePosition(passenger.transform.position, out NavMeshHit hit, 4f, NavMesh.AllAreas))
            {
                return false;
            }

            passenger.navAgent.Warp(hit.position);
        }

        return CanUseNavAgent(passenger);
    }

    public void HandleDestroyedQueueTarget(QueuableObject destroyedTarget)
    {
        if (destroyedTarget == null)
        {
            return;
        }

        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
            if (passenger == null || passenger.currentTarget != destroyedTarget)
            {
                continue;
            }

            UnassignTarget(passenger);
            passenger.currentSubState = Passenger.passengerSubStates.Idle;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
        }
    }

    public void HandleFacilityRegistered(StationFacility facility)
    {
        if (facility == null || activePassengers.Count == 0)
        {
            return;
        }

        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
            if (!TryGetRetargetableFacility(passenger, out StationFacility currentFacility))
            {
                continue;
            }

            TryTransferPassengerIfBeneficial(passenger, currentFacility, facility);
        }
    }

    private bool IsActivePassenger(Passenger passenger)
    {
        return passenger != null && passenger.isRegistered;
    }

    private void ResetFacilityChoicePreference(Passenger passenger)
    {
        if (passenger == null)
        {
            return;
        }

        passenger.ResetFacilityChoicePreference();
    }

    private void RecordFacilityChoiceEvaluation(Passenger passenger, bool hadChoice)
    {
        if (passenger == null)
        {
            return;
        }

        passenger.hasEvaluatedChoice = true;
        passenger.didntHaveChoice = !hadChoice;
    }

    private FacilityType GetPreferredFacilityType(Passenger passenger, Passenger.NeedType needType, IList<FacilityType> facilityTypes)
    {
        if (passenger == null || facilityTypes == null || facilityTypes.Count == 0)
        {
            return default;
        }

        if (passenger.preferredFacilityNeed != needType || !facilityTypes.Contains(passenger.preferredFacilityType))
        {
            passenger.preferredFacilityNeed = needType;
            passenger.preferredFacilityType = facilityTypes[Random.Range(0, facilityTypes.Count)];
        }

        return passenger.preferredFacilityType;
    }

    private bool TryGetRetargetableFacility(Passenger passenger, out StationFacility currentFacility)
    {
        currentFacility = passenger != null ? passenger.currentTarget as StationFacility : null;

        return passenger != null &&
               currentFacility != null &&
               passenger.currentSubState == Passenger.passengerSubStates.MovingToTarget &&
               passenger.currentSpecialTarget == Passenger.passengerSpecialTargets.None &&
               currentFacility.currentPerson != passenger &&
               CanUseNavAgent(passenger);
    }

    private bool CanTransferPassengerToFacility(StationFacility currentFacility, StationFacility candidateFacility)
    {
        return currentFacility != null &&
               candidateFacility != null &&
               currentFacility != candidateFacility &&
               currentFacility.facilityType == candidateFacility.facilityType;
    }

    private bool TrySendPassengerToNeedFacility(Passenger passenger, Passenger.NeedType needType)
    {
        if (passenger == null)
        {
            return false;
        }

        if (!TryResolveNeedFacility(passenger, needType, out StationFacility facility))
        {
            return false;
        }

        if (!GoToFacility(facility, passenger))
        {
            return false;
        }

        return true;
    }

    private bool TryResolveNeedFacility(Passenger passenger, Passenger.NeedType needType, out StationFacility facility)
    {
        facility = null;
        if (FacilityManager.Instance == null || passenger == null)
        {
            return false;
        }

        List<FacilityType> possibleFacilityTypes = FacilityManager.Instance.GetFacilitiesForNeed(needType);
        if (possibleFacilityTypes == null || possibleFacilityTypes.Count == 0)
        {
            return false;
        }

        List<FacilityType> unlockedFacilityTypes = FacilityManager.Instance.GetUnlockedFacilitiesForNeed(needType);
        if (unlockedFacilityTypes == null || unlockedFacilityTypes.Count == 0)
        {
            unlockedFacilityTypes = possibleFacilityTypes;
        }

        if (possibleFacilityTypes.Count > 1)
        {
            RecordFacilityChoiceEvaluation(passenger, unlockedFacilityTypes.Count > 1);
        }

        if (unlockedFacilityTypes.Count == 1)
        {
            facility = GetMostAccessibleFacility(
                unlockedFacilityTypes,
                passenger,
                serviceQueueTolerance,
                out _);

            return facility != null;
        }

        FacilityType preferredFacilityType = GetPreferredFacilityType(passenger, needType, unlockedFacilityTypes);
        facility = GetMostAccessibleFacility(preferredFacilityType, passenger, serviceQueueTolerance, out _);

        if (facility != null)
        {
            return true;
        }

        facility = GetMostAccessibleFacility(unlockedFacilityTypes, passenger, serviceQueueTolerance, out _);

        return facility != null;
    }

    private float EstimateFacilityDelay(Passenger passenger, StationFacility facility)
    {
        if (passenger == null || facility == null || !facility.CanAcceptPerson(passenger))
        {
            return Mathf.Infinity;
        }

        return EstimateQueueDelayToFacility(passenger, facility) + EstimateWalkTimeToService(passenger, facility);
    }

    private StationFacility GetMostAccessibleFacility(IList<FacilityType> facilityTypes, Passenger passenger, float maxWaitTime, out float bestWait)
    {
        bestWait = Mathf.Infinity;
        if (FacilityManager.Instance == null || facilityTypes == null || facilityTypes.Count == 0)
        {
            return null;
        }

        StationFacility bestFacility = null;
        for (int i = 0; i < facilityTypes.Count; i++)
        {
            List<StationFacility> facilities = FacilityManager.Instance.GetFacilities(facilityTypes[i]);
            if (facilities == null || facilities.Count == 0)
            {
                continue;
            }

            StationFacility candidateFacility = GetMostAccessibleFacility(facilities, passenger, maxWaitTime, out float candidateDelay);
            if (candidateFacility != null && candidateDelay < bestWait)
            {
                bestWait = candidateDelay;
                bestFacility = candidateFacility;
            }
        }

        return bestFacility;
    }

    private StationFacility GetMostAccessibleFacility(FacilityType facilityType, Passenger passenger, float maxWaitTime, out float bestWait)
    {
        bestWait = Mathf.Infinity;
        if (FacilityManager.Instance == null)
        {
            return null;
        }

        List<StationFacility> facilities = FacilityManager.Instance.GetFacilities(facilityType);
        if (facilities == null || facilities.Count == 0)
        {
            return null;
        }

        return GetMostAccessibleFacility(facilities, passenger, maxWaitTime, out bestWait);
    }

    private bool TryTransferPassengerIfBeneficial(Passenger passenger, StationFacility currentFacility, StationFacility candidateFacility)
    {
        if (!CanTransferPassengerToFacility(currentFacility, candidateFacility))
        {
            return false;
        }

        float currentDelay = EstimateFacilityDelay(passenger, currentFacility);
        float candidateDelay = EstimateFacilityDelay(passenger, candidateFacility);

        if (!float.IsFinite(currentDelay) ||
            !float.IsFinite(candidateDelay) ||
            candidateDelay + Mathf.Max(0f, serviceTransferMinimumTimeSavings) >= currentDelay)
        {
            return false;
        }

        return TryTransferPassengerToFacility(passenger, currentFacility, candidateFacility);
    }

    private float EstimateQueueDelayToFacility(Passenger passenger, StationFacility facility)
    {
        if (passenger == null || facility == null)
        {
            return Mathf.Infinity;
        }

        if (facility.currentPerson == passenger)
        {
            return 0f;
        }

        int peopleAhead = 0;
        bool passengerFound = false;
        List<Person> queuedPeople = facility.PeopleOnWay;

        if (queuedPeople != null)
        {
            for (int i = 0; i < queuedPeople.Count; i++)
            {
                Person queuedPerson = queuedPeople[i];
                if (queuedPerson == null)
                {
                    continue;
                }

                if (queuedPerson == passenger)
                {
                    passengerFound = true;
                    break;
                }

                peopleAhead++;
            }
        }

        if (!passengerFound &&
            facility.currentPerson != null &&
            (queuedPeople == null || !queuedPeople.Contains(facility.currentPerson)))
        {
            peopleAhead++;
        }

        return peopleAhead * facility.EstimatedServiceDuration;
    }

    private void HandleBlockedNeed(Passenger passenger, Passenger.NeedType needType)
    {
        if (passenger == null || needType == Passenger.NeedType.None)
        {
            return;
        }

        if (passenger.blockedNeed != needType || passenger.blockedNeedFailureStage == 0)
        {
            passenger.blockedNeed = needType;
            passenger.blockedNeedStartTime = Time.time;
            passenger.blockedNeedFailureStage = 1;
            passenger.nextBlockedNeedCheckTime = Time.time + BlockedNeedCheckInterval;
            passenger.blockedNeedWanderCenter = passenger.transform.position;
            passenger.nextBlockedNeedWanderTime = Time.time;
            ShowBlockedNeedIcon(passenger, needType, false);
            return;
        }

        if (Time.time < passenger.nextBlockedNeedCheckTime)
        {
            return;
        }

        passenger.nextBlockedNeedCheckTime = Time.time + BlockedNeedCheckInterval;

        float blockedDuration = Time.time - passenger.blockedNeedStartTime;
        float passiveDuration = Mathf.Max(0f, blockedNeedPassiveDuration);
        float urgentDuration = Mathf.Max(0f, blockedNeedUrgentDuration);

        if (passenger.blockedNeedFailureStage == 1 && blockedDuration >= passiveDuration)
        {
            passenger.blockedNeedFailureStage = 2;
        }

        ShowBlockedNeedIcon(passenger, needType, passenger.blockedNeedFailureStage >= 2);

        if (blockedDuration >= passiveDuration + urgentDuration)
        {
            GiveUpOnNeed(passenger, needType);
            return;
        }
    }

    private void ShowBlockedNeedIcon(Passenger passenger, Passenger.NeedType needType, bool shouldBlink)
    {
        Sprite needSprite = GetNeedSprite(needType);
        if (needSprite == null)
        {
            RemoveNeedIcon(passenger);
            return;
        }

        PassengerNeedIconController iconController = passenger.blockedNeedIcon;
        if (iconController == null)
        {
            Transform iconParent = GetNeedIconParent(passenger);
            if (iconParent == null)
            {
                return;
            }

            GameObject iconObject;
            if (needIconPrefab != null)
            {
                iconObject = Instantiate(needIconPrefab, iconParent);
            }
            else
            {
                iconObject = new GameObject("NeedIcon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                iconObject.transform.SetParent(iconParent, false);
            }

            iconController = iconObject.GetComponent<PassengerNeedIconController>();
            if (iconController == null)
            {
                iconController = iconObject.AddComponent<PassengerNeedIconController>();
            }

            passenger.blockedNeedIcon = iconController;
            iconController.Initialize(passenger, needSprite, GetNeedColor(needType), needIconWorldOffset);
        }
        else
        {
            iconController.SetSprite(needSprite);
        }

        iconController.SetNormalColor(GetNeedColor(needType));
        iconController.SetFailedOverlaySprite(failedNeedOverlaySprite);
        iconController.SetOverlayState(PassengerNeedIconController.OverlayState.None);
        iconController.SetMoneyOverlayState(PassengerNeedIconController.MoneyOverlayState.None);
        iconController.SetIconOpacity(1f);
        iconController.SetAlertState(shouldBlink, shouldBlink);
    }

    private void RemoveNeedIcon(Passenger passenger, bool fadeIcon = false)
    {
        if (passenger == null || passenger.blockedNeedIcon == null)
        {
            return;
        }

        if (fadeIcon)
        {
            passenger.blockedNeedIcon.FadeOutAndDestroy();
        }
        else
        {
            Destroy(passenger.blockedNeedIcon.gameObject);
        }

        passenger.blockedNeedIcon = null;
    }

    private void GiveUpOnNeed(Passenger passenger, Passenger.NeedType needType)
    {
        if (passenger == null)
        {
            return;
        }

        passenger.ClearNeed(needType);
        ResetFacilityChoicePreference(passenger);
        passenger.hasFailedNeed = true;
        passenger.hasGivenUpNeed = needType != Passenger.NeedType.Ticket;
        passenger.blockedNeed = Passenger.NeedType.None;
        passenger.blockedNeedStartTime = 0f;
        passenger.nextBlockedNeedCheckTime = 0f;
        passenger.blockedNeedFailureStage = 0;
        passenger.blockedNeedWanderCenter = Vector3.zero;
        passenger.nextBlockedNeedWanderTime = 0f;

        if (passenger.blockedNeedIcon != null)
        {
            UpdateGivenUpNeedIcon(passenger, needType);
        }

        if (needType == Passenger.NeedType.Ticket || passenger.shouldUseFacilitiesBeforeExit || passenger.assignedTrainService == null)
        {
            passenger.shouldUseFacilitiesBeforeExit = false;
            LeaveStation(passenger, true);
            return;
        }

        MoveToPlatformPosition(passenger, true);
    }

    private void UpdateGivenUpNeedIcon(Passenger passenger, Passenger.NeedType needType)
    {
        ShowBlockedNeedIcon(passenger, needType, false);
        if (passenger.blockedNeedIcon == null)
        {
            return;
        }

        passenger.blockedNeedIcon.SetSprite(GetNeedSprite(needType));
        passenger.blockedNeedIcon.SetNormalColor(GetNeedColor(needType));
        passenger.blockedNeedIcon.SetAlertState(false, false);
        passenger.blockedNeedIcon.SetOverlayState(PassengerNeedIconController.OverlayState.Failed);
        passenger.blockedNeedIcon.SetMoneyOverlayState(PassengerNeedIconController.MoneyOverlayState.None);
        passenger.blockedNeedIcon.SetIconOpacity(0.4f);
    }

    private void TryWanderWhileBlocked(Passenger passenger)
    {
        if (!CanUseNavAgent(passenger))
        {
            return;
        }

        if (passenger.currentSpecialTarget == Passenger.passengerSpecialTargets.BlockedNeedWander)
        {
            return;
        }

        if (Time.time < passenger.nextBlockedNeedWanderTime)
        {
            return;
        }

        float wanderRadius = Mathf.Max(0.5f, blockedNeedWanderRadius);
        for (int attempt = 0; attempt < 8; attempt++)
        {
            Vector2 offset2D = Random.insideUnitCircle * wanderRadius;
            Vector3 targetPosition = passenger.blockedNeedWanderCenter + new Vector3(offset2D.x, 0f, offset2D.y);

            if (!NavMesh.SamplePosition(targetPosition, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                continue;
            }

            passenger.navAgent.SetDestination(hit.position);
            passenger.navAgent.stoppingDistance = 0.2f;
            passenger.currentSubState = Passenger.passengerSubStates.MovingToTarget;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.BlockedNeedWander;
            passenger.nextBlockedNeedWanderTime = Time.time + Random.Range(
                blockedNeedWanderIntervalMin,
                Mathf.Max(blockedNeedWanderIntervalMin, blockedNeedWanderIntervalMax));
            return;
        }

        passenger.nextBlockedNeedWanderTime = Time.time + 1f;
    }

    private Transform GetNeedIconParent(Passenger passenger)
    {
        if (WorldSpacePromptCoordinator.Instance != null && WorldSpacePromptCoordinator.Instance.worldSpaceCanvas != null)
        {
            return WorldSpacePromptCoordinator.Instance.worldSpaceCanvas.transform;
        }

        if (passenger != null)
        {
            passenger.CreateNewPersonalCanvas(passenger);
            if (passenger.personalCanvas != null)
            {
                return passenger.personalCanvas.transform;
            }
        }

        return null;
    }

    private Sprite GetNeedSprite(Passenger.NeedType needType)
    {
        switch (needType)
        {
            case Passenger.NeedType.Ticket:
                return GetTicketNeedSprite();
            case Passenger.NeedType.Thirst:
                return thirstNeedSprite;
            case Passenger.NeedType.Hunger:
                return hungerNeedSprite;
            case Passenger.NeedType.Energy:
                return energyNeedSprite;
            case Passenger.NeedType.Hygiene:
                return hygieneNeedSprite;
            default:
                return null;
        }
    }

    private Color GetNeedColor(Passenger.NeedType needType)
    {
        switch (needType)
        {
            case Passenger.NeedType.Ticket:
                return ticketNeedColor;
            case Passenger.NeedType.Thirst:
                return thirstNeedColor;
            case Passenger.NeedType.Hunger:
                return hungerNeedColor;
            case Passenger.NeedType.Energy:
                return energyNeedColor;
            case Passenger.NeedType.Hygiene:
                return hygieneNeedColor;
            default:
                return Color.white;
        }
    }

    private void ClearBlockedNeed(Passenger passenger, bool fadeIcon = false)
    {
        if (passenger == null)
        {
            return;
        }

        passenger.blockedNeed = Passenger.NeedType.None;
        passenger.blockedNeedStartTime = 0f;
        passenger.nextBlockedNeedCheckTime = 0f;
        passenger.blockedNeedFailureStage = 0;
        passenger.blockedNeedWanderCenter = Vector3.zero;
        passenger.nextBlockedNeedWanderTime = 0f;
        passenger.hasFailedNeed = false;
        passenger.hasGivenUpNeed = false;
        RemoveNeedIcon(passenger, fadeIcon);
    }

    private bool CanUseNavAgent(Passenger passenger)
    {
        return passenger != null &&
               passenger.navAgent != null &&
               passenger.navAgent.isActiveAndEnabled &&
               passenger.navAgent.isOnNavMesh;
    }
    
    private bool GoToFacility(StationFacility bestMachine, Passenger passenger)
    {
        if (bestMachine != null && passenger != null && CanUseNavAgent(passenger))
        {
            if (!bestMachine.AssignPerson(passenger))
            {
                return false;
            }

            passenger.currentTarget = bestMachine;
            passenger.currentSubState = Passenger.passengerSubStates.MovingToTarget;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
            SetPassengerDestinationToQueueTarget(passenger, bestMachine);

            return true;
        }

        return false;
    }

    private bool TryTransferPassengerToFacility(Passenger passenger, StationFacility currentFacility, StationFacility newFacility)
    {
        if (passenger == null || currentFacility == null || newFacility == null || currentFacility == newFacility)
        {
            return false;
        }

        currentFacility.RemovePerson(passenger);
        passenger.currentTarget = null;

        if (GoToFacility(newFacility, passenger))
        {
            return true;
        }

        GoToFacility(currentFacility, passenger);
        return false;
    }

    private void SetPassengerDestinationToQueueTarget(Passenger passenger, QueuableObject target)
    {
        if (!CanUseNavAgent(passenger) || target == null)
        {
            return;
        }

        Vector3 targetPosition = target.GetQueuePositionFor(passenger);
        passenger.navAgent.stoppingDistance = GetTargetStoppingDistance(target, passenger);

        if (NavMesh.SamplePosition(targetPosition, out NavMeshHit hit, 4f, NavMesh.AllAreas))
        {
            passenger.navAgent.SetDestination(hit.position);
        }
        else
        {
            passenger.navAgent.SetDestination(targetPosition);
        }
    }
    
    private void UpdateQueuePosition(Passenger passenger)
    {
        if (passenger.currentTarget == null) return;
        if (!CanUseNavAgent(passenger)) return;

        passenger.navAgent.stoppingDistance = GetTargetStoppingDistance(passenger.currentTarget, passenger);
    }
    
    private void MoveToPlatformPosition(Passenger passenger, bool preserveNeedFailureState = false)
    {
        PlatformController targetPlatform = passenger.assignedTrainService.assignedPlatform;

        if (targetPlatform == null)
        {
            LeaveStation(passenger, preserveNeedFailureState);
            return;
        }

        if (!CanUseNavAgent(passenger))
        {
            return;
        }
        
        bool foundValidPosition = false;
        NavMeshHit hit = new NavMeshHit();
        int attempts = 0;
        
        while (!foundValidPosition && attempts < 10)
        {
            passenger.trainWaitPosition = targetPlatform.GetRandomWaitPosition();
            
            if (NavMesh.SamplePosition(passenger.trainWaitPosition, out hit, 2f, NavMesh.AllAreas))
            {
                foundValidPosition = true;
            }
            attempts++;
        }
                        
        if (foundValidPosition)
        {
            passenger.navAgent.SetDestination(hit.position);
            passenger.navAgent.stoppingDistance = Random.Range(1f, 3f); 
            passenger.currentSubState = Passenger.passengerSubStates.MovingToTarget;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.Platform;
        }
        else
        {
            LeaveStation(passenger, preserveNeedFailureState);
        }
    }
    
    public void ReceiveTicket(Passenger passenger)
    {
        if (passenger != null)
        {
            if (passenger.currentTarget != null)
            {
                passenger.currentTarget.RemovePerson(passenger);
                passenger.currentTarget = null;
            }
            passenger.hasTicket = true;
            ResetFacilityChoicePreference(passenger);
            ClearBlockedNeed(passenger, true);
            passenger.currentSubState = Passenger.passengerSubStates.Idle;
            if (passenger.assignedTrainService != null)
            {
                EconomyManager.Instance.AddMoney(passenger.assignedTrainService.trainData.costPerRide);
            }

            if (ProgressionManager.Instance != null)
            {
                ProgressionManager.Instance.RecordTicketSold();
            }
            
            ApplyPassengerVisuals(passenger);
            
            MaterializeAnimator animator = passenger.GetComponent<MaterializeAnimator>();
            if (animator != null) animator.Pop();
        }
    }
    
    public void MeetNeedFromTarget(Passenger.NeedType needType, Passenger passenger)
    {
        if (passenger != null)
        {
            if (passenger.currentTarget != null)
            {
                passenger.currentTarget.RemovePerson(passenger);
                passenger.currentTarget = null;
            }

            passenger.ClearNeed(needType);
            ResetFacilityChoicePreference(passenger);
            passenger.hasGivenUpNeed = false;
            ClearBlockedNeed(passenger, true);
            passenger.currentSubState = Passenger.passengerSubStates.Idle;

            if (ProgressionManager.Instance != null)
            {
                ProgressionManager.Instance.RecordNeedFulfilled();
            }
            
            MaterializeAnimator animator = passenger.GetComponent<MaterializeAnimator>();
            if (animator != null) animator.Pop();
        }
    }

    public bool HasReachedTarget(Passenger passenger)
    {
        if (passenger.navAgent.pathPending) return false;
        
        Vector3 flatPassenger = new Vector3(passenger.transform.position.x, 0, passenger.transform.position.z);
        Vector3 flatDestination = new Vector3(passenger.navAgent.destination.x, 0, passenger.navAgent.destination.z);
        
        float actualDistance = Vector3.Distance(flatPassenger, flatDestination);
        
        if (actualDistance <= passenger.navAgent.stoppingDistance + 0.2f)
        {
            return true;
        }

        return false;
    }
    
    public void OnTicketBarrierDenial(Passenger passenger)
    {
        if (passenger.isTicketEvader)
        {
            passenger.hasBypassedBarrier = true;
            return;
        }

        if (!passenger.hasTicket)
        {
            LeaveStation(passenger);
        }
    }
    
    public void TrainArrived(TrainService arrivingService)
    {
        TrainDoorController[] doors = arrivingService.physicalTrainInstance.GetComponentsInChildren<TrainDoorController>();
        
        foreach (TrainDoorController door in doors)
        {
            door.StartBoardingProcess(arrivingService);
        }
        
        NotifyDoorsReady(arrivingService);
    }

    public void NotifyDoorsReady(TrainService service)
    {
        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
            
            if (passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform &&
                passenger.assignedTrainService == service &&
                passenger.currentTarget == null) 
            {
                SendPassengerToTrainDoor(passenger, service);
            }
        }
    }

    public void SendPassengerToTrainDoor(Passenger passenger, TrainService service)
    {
        if (service.physicalTrainInstance == null) return;
        if (!CanUseNavAgent(passenger)) return;

        TrainDoorController[] doors = service.physicalTrainInstance.GetComponentsInChildren<TrainDoorController>();
        if (doors.Length == 0) return;

        float closestDistSqr = Mathf.Infinity;
        TrainDoorController closestDoor = null;
                
        foreach(TrainDoorController door in doors)
        {
            float distSqr = (passenger.transform.position - door.transform.position).sqrMagnitude;
            if (distSqr < closestDistSqr)
            {
                closestDistSqr = distSqr;
                closestDoor = door;
            }
        }
                
        if (closestDoor != null && closestDoor.state == TrainDoorController.MachineState.Entering)
        {
            if (passenger.currentTarget != null)
            {
                passenger.currentTarget.RemovePerson(passenger);
            }
                    
            passenger.currentTarget = closestDoor;
            closestDoor.AssignPerson(passenger);

            passenger.navAgent.stoppingDistance = GetTargetStoppingDistance(closestDoor, passenger);
            if (NavMesh.SamplePosition(closestDoor.transform.position, out NavMeshHit hit, 2f, NavMesh.AllAreas))
            {
                Vector3 targetPosition = closestDoor.GetQueuePositionFor(passenger);
                if (NavMesh.SamplePosition(targetPosition, out NavMeshHit queueHit, 2.5f, NavMesh.AllAreas))
                {
                    passenger.navAgent.SetDestination(queueHit.position);
                }
                else
                {
                    passenger.navAgent.SetDestination(hit.position);
                }
            }
            else
            {
                passenger.navAgent.SetDestination(closestDoor.GetQueuePositionFor(passenger));
            }

            passenger.currentSubState = Passenger.passengerSubStates.MovingToTarget;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None; 
        }
    }
    
    public bool ArePassengersWaitingForTrain(TrainService service)
    {
        for (int i = 0; i < activePassengers.Count; i++)
        {
            Passenger passenger = activePassengers[i];
            
            if (passenger.assignedTrainService == service && 
                passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform)
            {
                return true;
            }
        }
        
        return false;
    }

    public void CallWaitingPassengersToDoors(TrainService service)
    {
        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
            
            if (passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform &&
                passenger.assignedTrainService == service &&
                passenger.currentTarget == null) 
            {
                SendPassengerToTrainDoor(passenger, service);
            }
        }
    }

    public void OnTrainServiceReassigned(TrainService service, PlatformController previousPlatform, PlatformController newPlatform)
    {
        if (service == null || previousPlatform == null || newPlatform == null || previousPlatform == newPlatform)
        {
            return;
        }

        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
            if (passenger == null || passenger.assignedTrainService != service)
            {
                continue;
            }

            bool shouldRedirectImmediately =
                passenger.currentTarget is TrainDoorController ||
                passenger.currentSpecialTarget == Passenger.passengerSpecialTargets.Platform ||
                passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform;

            if (!shouldRedirectImmediately)
            {
                continue;
            }

            RedirectPassengerToPlatformWait(passenger, passenger.hasFailedNeed);
        }
    }

    public void ResetWaitingPassengersForNextTrain(TrainService service)
    {
        if (service == null)
        {
            return;
        }

        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
            if (passenger == null ||
                passenger.assignedTrainService != service ||
                passenger.currentMasterState != Passenger.passengerMasterStates.OnPlatform)
            {
                continue;
            }

            RedirectPassengerToPlatformWait(passenger, passenger.hasFailedNeed);
        }
    }

    public Passenger SpawnExitingPassenger(Vector3 spawnPos, Quaternion spawnRot, TrainService service)
    {
        Vector3 finalSpawnPos = spawnPos;
        if (NavMesh.SamplePosition(spawnPos, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            finalSpawnPos = hit.position;
        }

        Passenger newPassenger = Instantiate(passengerPrefab, finalSpawnPos, spawnRot).GetComponent<Passenger>();
        
        if (newPassenger.navAgent != null)
        {
            newPassenger.navAgent.enabled = false;
        }

        SetPassengerTransformFromNavMeshPosition(newPassenger, finalSpawnPos);

        newPassenger.transform.parent = transform;

        newPassenger.assignedTrainService = service;
        ApplyPassengerVisuals(newPassenger);

        TrainService connectingService = GetConnectingTrainService(service);
        newPassenger.assignedTrainService = connectingService;

        RegisterPassenger(newPassenger);
        newPassenger.hasTicket = connectingService == null;
        newPassenger.shouldUseFacilitiesBeforeExit = connectingService == null && Random.value < disembarkingFacilityUsageChance;

        if (connectingService != null || newPassenger.shouldUseFacilitiesBeforeExit)
        {
            RollPassengerNeedsForTrain(newPassenger, service != null ? service.trainData : null, newPassenger.shouldUseFacilitiesBeforeExit);

            if (newPassenger.shouldUseFacilitiesBeforeExit && !newPassenger.HasAnyNeed())
            {
                newPassenger.shouldUseFacilitiesBeforeExit = false;
            }
        }
        
        MaterializeAnimator animator = newPassenger.GetComponent<MaterializeAnimator>();
        if (animator != null) animator.Pop();
        
        return newPassenger;
    }

    public void FinaliseExitingPassenger(Passenger passenger)
    {
        EnablePassengerNavAgentAtCurrentPosition(passenger);

        if (passenger.assignedTrainService != null)
        {
            passenger.shouldUseFacilitiesBeforeExit = false;
            passenger.currentSubState = Passenger.passengerSubStates.Idle;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
            DecideNextAction(passenger);
            return;
        }

        if (passenger.shouldUseFacilitiesBeforeExit && passenger.HasAnyNeed())
        {
            passenger.currentSubState = Passenger.passengerSubStates.Idle;
            passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
            DecideNextAction(passenger);
            return;
        }

        passenger.shouldUseFacilitiesBeforeExit = false;
        LeaveStation(passenger);
    }

    public void BoardTrain(Passenger passenger)
    {
        if (passenger.currentTarget != null)
        {
            passenger.currentTarget.RemovePerson(passenger);
        }

        if (ProgressionManager.Instance != null)
        {
            ProgressionManager.Instance.RecordPassengerBoarded();
        }

        UnregisterPassenger(passenger);
    }

    private void RedirectPassengerToPlatformWait(Passenger passenger, bool preserveNeedFailureState = false)
    {
        if (passenger == null || !PreparePassengerForPlatformRedirect(passenger))
        {
            return;
        }

        UnassignTarget(passenger);
        passenger.currentSubState = Passenger.passengerSubStates.Idle;
        passenger.currentSpecialTarget = Passenger.passengerSpecialTargets.None;
        MoveToPlatformPosition(passenger, preserveNeedFailureState);
    }

    private Sprite GetTicketNeedSprite()
    {
        if (ticketNeedSprite != null)
        {
            return ticketNeedSprite;
        }

        if (runtimeTicketNeedSprite == null)
        {
            ObjectBuildable ticketMachineBuildable = Resources.Load<ObjectBuildable>("BuildItems/TicketMachine");
            if (ticketMachineBuildable != null)
            {
                runtimeTicketNeedSprite = ticketMachineBuildable.icon;
            }
        }

        return runtimeTicketNeedSprite;
    }
    
    public void TrainServiceEnded(TrainService concludingService)
    {
        for (int i = activePassengers.Count - 1; i >= 0; i--)
        {
            Passenger passenger = activePassengers[i];
        
            if (passenger == null) continue;

            if (passenger.assignedTrainService == concludingService)
            {
                if (EconomyManager.Instance != null)
                {
                    EconomyManager.Instance.RefundTicket(passenger);
                }

                LeaveStation(passenger);
                passenger.assignedTrainService = null;
            }
        }
    }

    public void OnCaughtByDrone(Passenger passenger)
    {
        UnassignTarget(passenger);
        
        passenger.hasBypassedBarrier = false; 
        passenger.currentSubState = Passenger.passengerSubStates.InteractingWithSomething;

        if (EconomyManager.Instance != null)
        {
            EconomyManager.Instance.AddMoney(CaughtEvaderFineAmount);
        }

        if (WorldSpacePromptCoordinator.Instance != null)
        {
            WorldSpacePromptCoordinator.Instance.CreateWorldPrompt(
                $"+${CaughtEvaderFineAmount}", 
                passenger.transform.position + Vector3.up * 3f, 
                Color.darkGreen);
        }

        passenger.navAgent.enabled = false;
        
        MaterializeAnimator animator = passenger.GetComponent<MaterializeAnimator>();
        if (animator != null)
        {
            animator.Dematerialize(() => 
            {
                UnregisterPassenger(passenger);
            });
        }
        else
        {
            UnregisterPassenger(passenger);
        }
    }

    public void SpawnPassengerForService(TrainService service)
    {
        if (service == null || !HasMaterializer())
        {
            return;
        }

        Vector3 spawnPoint = GetRandomSpawnPoint();
        Vector3 finalSpawnPoint = spawnPoint;
        
        if (NavMesh.SamplePosition(spawnPoint, out NavMeshHit hit, 2f, NavMesh.AllAreas))
        {
            finalSpawnPoint = hit.position;
        }

        Passenger newPassenger = Instantiate(passengerPrefab, finalSpawnPoint, Quaternion.identity).GetComponent<Passenger>();
        newPassenger.transform.parent = transform;

        newPassenger.assignedTrainService = service;
        RollPassengerNeedsForTrain(newPassenger, service.trainData);
        newPassenger.isTicketEvader = RollTicketEvader(service);
        
        RegisterPassenger(newPassenger);
        newPassenger.TimeToGoToPlatform = Time.time + Random.Range(10f, 60f);
        newPassenger.navAgent.avoidancePriority = Random.Range(50, 100);
        
        if (newPassenger.navAgent != null)
        {
            newPassenger.navAgent.enabled = false;
        }

        SetPassengerTransformFromNavMeshPosition(newPassenger, finalSpawnPoint);

        MaterializeAnimator animator = newPassenger.GetComponent<MaterializeAnimator>();
        if (animator != null)
        {
            animator.Materialize(() => 
            {
                if (newPassenger != null && newPassenger.gameObject != null)
                {
                    EnablePassengerNavAgentAtCurrentPosition(newPassenger);
                    DecideNextAction(newPassenger);
                }
            });
        }
        else
        {
            EnablePassengerNavAgentAtCurrentPosition(newPassenger);
            DecideNextAction(newPassenger);
        }
    }

    public void ApplyPassengerVisuals(Passenger passenger)
    {
        Color passengerColor = Color.gray;
        if (passenger.assignedTrainService != null && passenger.assignedTrainService.trainData != null)
        {
            passengerColor = passenger.assignedTrainService.trainData.trainColor;
        }

        if (passenger.visorRenderer != null)
        {
            Paint.All(passenger.visorRenderer, passengerColor);
        }
        else if (passenger.transform.childCount > 1)
        {
            Paint.All(passenger.transform.GetChild(1).GetComponent<MeshRenderer>(), passengerColor);
        }

        if (passenger.drawn == null) return;
        foreach (Together.Part part in passenger.drawn)
        {
            part.material = part.look.sharedMaterial;
            part.with = null;
        }
    }

    /// Everyone who has a train to catch, for the save. People on their way out aren't worth keeping.
    public void CaptureCrowd(List<PersonSaveData> crowd)
    {
        foreach (Passenger passenger in activePassengers)
        {
            if (passenger == null || passenger.assignedTrainService == null || passenger.assignedTrainService.trainData == null) continue;
            Vector3 at = passenger.transform.position;
            crowd.Add(new PersonSaveData
            {
                trainId = passenger.assignedTrainService.trainData.name,
                x = Mathf.Round(at.x * 100f) / 100f,
                z = Mathf.Round(at.z * 100f) / 100f,
                turn = Mathf.Round(passenger.transform.eulerAngles.y),
                onPlatform = passenger.currentMasterState == Passenger.passengerMasterStates.OnPlatform,
                hasTicket = passenger.hasTicket,
                evader = passenger.isTicketEvader,
                hunger = passenger.needsHunger,
                thirst = passenger.needsThirst,
                energy = passenger.needsEnergy,
                hygiene = passenger.needsHygiene
            });
        }
    }

    /// Puts back someone who was here when the station was saved. They decide for themselves what to do next.
    public void RestorePassenger(TrainService service, PersonSaveData saved)
    {
        const float floorHeight = 1f;
        if (service == null || !NavMesh.SamplePosition(new Vector3(saved.x, floorHeight, saved.z), out NavMeshHit hit, 4f, NavMesh.AllAreas)) return;

        Passenger passenger = Instantiate(passengerPrefab, hit.position, Quaternion.Euler(0f, saved.turn, 0f), transform).GetComponent<Passenger>();
        passenger.assignedTrainService = service;
        passenger.hasTicket = saved.hasTicket;
        passenger.isTicketEvader = saved.evader;
        passenger.needsHunger = saved.hunger;
        passenger.needsThirst = saved.thirst;
        passenger.needsEnergy = saved.energy;
        passenger.needsHygiene = saved.hygiene;
        passenger.currentMasterState = saved.onPlatform ? Passenger.passengerMasterStates.OnPlatform : Passenger.passengerMasterStates.InStation;
        RegisterPassenger(passenger);
        if (saved.hasTicket) ApplyPassengerVisuals(passenger);

        passenger.navAgent.avoidancePriority = Random.Range(50, 100);
        passenger.navAgent.enabled = false;
        SetPassengerTransformFromNavMeshPosition(passenger, hit.position);
        EnablePassengerNavAgentAtCurrentPosition(passenger);
    }

    public void RegisterPassenger(Passenger passenger)
    {
        if (!passenger.isRegistered)
        {
            passenger.isRegistered = true;
            activePassengers.Add(passenger);
            Together.Join(passenger);
        }
    }
    
    public void UnregisterPassenger(Passenger passenger)
    {
        if (passenger.isRegistered)
        {
            passenger.isRegistered = false;
            activePassengers.Remove(passenger);
            Destroy(passenger.gameObject);
        }
    }

    private StationFacility GetMostAccessibleFacility(List<StationFacility> facilities, Passenger passenger, float maxWaitTime, out float bestWait)
    {
        bestWait = Mathf.Infinity;
        if (facilities == null || facilities.Count == 0 || passenger == null)
        {
            return null;
        }

        StationFacility bestFacility = null;

        for (int i = 0; i < facilities.Count; i++)
        {
            StationFacility facility = facilities[i];
            if (facility == null || !facility.CanAcceptPerson(passenger))
            {
                continue;
            }

            float estimatedWait = facility.GetEstimatedQueueWaitTime();
            float estimatedWalkTime = EstimateWalkTimeToService(passenger, facility);
            float totalEstimatedDelay = estimatedWait + estimatedWalkTime;

            // Cross-platform facilities should stay viable; delay only affects ordering.
            if (totalEstimatedDelay < bestWait)
            {
                bestWait = totalEstimatedDelay;
                bestFacility = facility;
            }
        }

        return bestFacility;
    }

    private float GetTargetStoppingDistance(QueuableObject target, Passenger passenger)
    {
        if (target != null)
        {
            return target.GetStoppingDistanceFor(passenger);
        }

        return 0.1f;
    }

    private float EstimateWalkTimeToService(Passenger passenger, QueuableObject target)
    {
        if (passenger == null || target == null)
        {
            return Mathf.Infinity;
        }

        Vector3 targetPosition = GetEstimatedQueueTargetPosition(target, passenger);
        Vector3 routeDestination = targetPosition;

        if (NavMesh.SamplePosition(targetPosition, out NavMeshHit targetHit, 4f, NavMesh.AllAreas))
        {
            routeDestination = targetHit.position;
        }

        float routeDistance = EstimateRouteDistance(passenger.transform.position, routeDestination);
        float walkSpeed = GetEstimatedWalkSpeed(passenger);
        return routeDistance / walkSpeed;
    }

    private float EstimateRouteDistance(Vector3 startPosition, Vector3 destination)
    {
        if (facilityRoutePath != null &&
            NavMesh.CalculatePath(startPosition, destination, NavMesh.AllAreas, facilityRoutePath) &&
            facilityRoutePath.status == NavMeshPathStatus.PathComplete)
        {
            return GetPathLength(facilityRoutePath);
        }

        Vector3 flatOffset = destination - startPosition;
        flatOffset.y = 0f;
        return flatOffset.magnitude;
    }

    private float GetPathLength(NavMeshPath path)
    {
        if (path == null || path.corners == null || path.corners.Length < 2)
        {
            return 0f;
        }

        float distance = 0f;
        for (int i = 1; i < path.corners.Length; i++)
        {
            distance += Vector3.Distance(path.corners[i - 1], path.corners[i]);
        }

        return distance;
    }

    private float GetEstimatedWalkSpeed(Passenger passenger)
    {
        if (passenger != null && passenger.navAgent != null)
        {
            return Mathf.Max(0.1f, passenger.navAgent.speed);
        }

        return FallbackPassengerWalkSpeed;
    }

    private void RollPassengerNeedsForTrain(Passenger passenger, Train trainProfile, bool requireAtLeastOne = false)
    {
        if (passenger == null)
        {
            return;
        }

        if (trainProfile != null)
        {
            passenger.RollNeeds(
                trainProfile.hungerNeedChance > 0f,
                trainProfile.thirstNeedChance > 0f,
                trainProfile.energyNeedChance > 0f,
                trainProfile.hygieneNeedChance > 0f,
                requireAtLeastOne,
                trainProfile);
            return;
        }

        passenger.RollNeeds(
            hungerNeedChance > 0f,
            thirstNeedChance > 0f,
            energyNeedChance > 0f,
            hygieneNeedChance > 0f,
            requireAtLeastOne,
            null);
    }

    private bool RollTicketEvader(TrainService service)
    {
        float adjustedChance = ticketEvaderChance;
        if (service != null && service.trainData != null)
        {
            adjustedChance *= Mathf.Max(0f, service.trainData.evasionChanceMultiplier);
        }

        return Random.value < Mathf.Clamp01(adjustedChance / 100f);
    }

    private TrainService GetConnectingTrainService(TrainService sourceService)
    {
        if (sourceService == null || sourceService.trainData == null)
        {
            return null;
        }

        if (Random.value >= sourceService.trainData.connectingTrainChance || TrainManager.Instance == null)
        {
            return null;
        }

        List<TrainService> candidates = new List<TrainService>();
        for (int i = 0; i < TrainManager.Instance.activeTrainServices.Count; i++)
        {
            TrainService candidate = TrainManager.Instance.activeTrainServices[i];
            if (candidate == null || candidate == sourceService || candidate.trainData == null)
            {
                continue;
            }

            candidates.Add(candidate);
        }

        if (candidates.Count == 0)
        {
            return null;
        }

        return candidates[Random.Range(0, candidates.Count)];
    }

    private Vector3 GetEstimatedQueueTargetPosition(QueuableObject target, Passenger passenger)
    {
        if (target == null)
        {
            return passenger != null ? passenger.transform.position : Vector3.zero;
        }

        if (passenger != null && target.PeopleOnWay != null && target.PeopleOnWay.Contains(passenger))
        {
            return target.GetQueuePositionFor(passenger);
        }

        if (target.queueLineMode == QueueLineMode.StoppingDistance)
        {
            return target.transform.position + (target.transform.forward * target.stoppingDistanceTargetDistance);
        }

        int queueIndex = target.PeopleOnWay != null ? target.PeopleOnWay.Count : 0;
        if (target.queueStyle == QueueStyle.FrontOnly)
        {
            float distance = target.baseDistance + (queueIndex * target.queueSpacing);
            return target.transform.position + (target.transform.forward * distance);
        }

        int side = passenger != null ? Mathf.Abs(passenger.GetHashCode()) % 4 : queueIndex % 4;
        int depth = 0;

        if (target.PeopleOnWay != null && passenger != null)
        {
            for (int i = 0; i < target.PeopleOnWay.Count; i++)
            {
                Person queuedPerson = target.PeopleOnWay[i];
                if (queuedPerson != null && Mathf.Abs(queuedPerson.GetHashCode()) % 4 == side)
                {
                    depth++;
                }
            }
        }
        else
        {
            depth = queueIndex / 4;
        }

        Vector3 direction = target.transform.forward;
        switch (side)
        {
            case 0:
                direction = target.transform.forward;
                break;
            case 1:
                direction = target.transform.right;
                break;
            case 2:
                direction = -target.transform.forward;
                break;
            case 3:
                direction = -target.transform.right;
                break;
        }

        float offsetDistance = target.baseDistance + (depth * target.queueSpacing);
        return target.transform.position + (direction * offsetDistance);
    }
}
