using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Serialization;
using UnityEngine.UI;

public abstract class Person : MonoBehaviour
{
    public NavMeshAgent navAgent;
    protected virtual bool UseRandomizedNavAgentSpeed => true;
    
    [SerializeField] private GameObject PersonalCanvasPrefab;
    
    public float needReductionRate = 0.5f;

    public GameObject personalCanvas;
    public DialogueData dialogueData;
    public ExpressionData expressionData;
    
    private float tickLength = 0.1f;
    private float tickTimer = 0f;

    public Vector3 PreviousPosition;

    /// What this one is drawn from, when Together draws everyone at once.
    [System.NonSerialized] public Together.Part[] drawn;

    protected virtual void Awake()
    {
        navAgent = GetComponent<NavMeshAgent>();
        
        if (navAgent != null && UseRandomizedNavAgentSpeed)
        {
            navAgent.speed = Random.Range(3f, 4f);
        }
    }

    protected abstract void OnTick(float tickLength);

    void Update()
    {
        tickTimer += Time.deltaTime;
        if (tickTimer >= tickLength)
        {
            OnTick(tickTimer);
            tickTimer = 0f;
        }
    }
    
    public virtual void CreateNewPersonalCanvas(Person person)
    {
        if (person == null) return;
        
        if (person.personalCanvas != null)
        {
            Destroy(person.personalCanvas.gameObject);
        }

        GameObject personalCanvas = Instantiate(PersonalCanvasPrefab);
        person.personalCanvas = personalCanvas;
        personalCanvas.transform.SetParent(person.transform, false);
        personalCanvas.transform.localPosition = Vector3.up * 5f;
        PointerUiUtility.DisableWorldSpaceCanvasInteraction(personalCanvas);
    }

    public virtual void DestroyPersonalCanvas(Person person)
    {
        if (person.personalCanvas != null)
        {
            Destroy(person.personalCanvas.gameObject);
            person.personalCanvas = null;
        }
    }

    public virtual void Dialogue(Person person, string text, Color color, float duration)
    {
        CreateNewPersonalCanvas(person);
        
        if (person.personalCanvas != null)
        {
            if (text.Length != 0 && person.personalCanvas != null)
            {
                TextMeshProUGUI dialogueText = person.personalCanvas.transform.GetChild(0).GetChild(0).GetComponent<TextMeshProUGUI>();
                dialogueText.color = color;
                dialogueText.text = text;
                person.personalCanvas.transform.GetChild(0).GetChild(0).gameObject.SetActive(true);
            }
        
            StartCoroutine(ExecuteAfterDelay(duration, () => DestroyPersonalCanvas(person)));
        }
    }
    
    public virtual void Expression(Person person, Sprite sprite, float duration)
    {
        CreateNewPersonalCanvas(person);

        if (sprite != null)
        {
            Image expressionImage = person.personalCanvas.transform.GetChild(1).GetComponent<Image>();
            expressionImage.sprite = sprite;
            person.personalCanvas.transform.GetChild(1).gameObject.SetActive(true);
        }
        
        StartCoroutine(ExecuteAfterDelay(duration, () => DestroyPersonalCanvas(person)));
    }
    
    public void FaceTarget(Vector3 targetPosition, float rotationSpeedDegreesPerSecond = 180f, float deltaTime = -1f)
    {
        Vector3 direction = targetPosition - transform.position;
        direction.y = 0f;

        if (direction.sqrMagnitude > 0.0001f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(direction.normalized);
            if (Mathf.Abs(Quaternion.Dot(transform.rotation, targetRotation)) > 0.99999f) return;
            float appliedDeltaTime = deltaTime >= 0f ? deltaTime : Time.deltaTime;
            float maxDegreesDelta = Mathf.Max(0f, rotationSpeedDegreesPerSecond) * appliedDeltaTime;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, maxDegreesDelta);
        }
    }
    
    public static System.Collections.IEnumerator ExecuteAfterDelay(float delay, System.Action action)
    {
        yield return new WaitForSeconds(delay);
        action.Invoke();
    }
}
