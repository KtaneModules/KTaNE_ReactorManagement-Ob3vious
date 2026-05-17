using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using UnityEngine;

public class ReactorManagementScript : MonoBehaviour
{
    public bool TwitchPlaysActive;

    public KMSelectable[] Buttons;
    public Transform Dial;

    private KMNeedyModule _module;
    private bool _isAlive = false;
    private int _heldButton = -1;

    private float _heatLevel;
    private float _rodLevel;

    private float _dialValue = 0;

    void Start()
    {
        _module = GetComponent<KMNeedyModule>();

        for (int i = 0; i < Buttons.Length; i++)
        {
            int i2 = i;
            Buttons[i].OnInteract += () =>
            {
                _heldButton = i2;
                Buttons[i2].AddInteractionPunch(0.5f);
                GetComponent<KMAudio>().PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonPress, Buttons[i2].transform);
                return false;
            };

            Buttons[i].OnInteractEnded += () =>
            {
                if (_heldButton == i2)
                    _heldButton = -1;
                GetComponent<KMAudio>().PlayGameSoundAtTransform(KMSoundOverride.SoundEffect.ButtonRelease, Buttons[i2].transform);
            };
        }

        _module.OnNeedyActivation += () => { StartCoroutine(GameplayLoop()); StartCoroutine(ManageDial()); };
        _module.OnNeedyDeactivation += () => { _isAlive = false; };
    }

    private IEnumerator GameplayLoop()
    {
        _heatLevel = 0.5f;
        _rodLevel = 0.125f;

        float drainRate = 0;
        float drainTimer = 0;

        _isAlive = true;

        while (_isAlive)
        {
            _module.SetNeedyTimeRemaining(99);

            _heatLevel *= 1 + _rodLevel * Time.deltaTime / 2;
            _heatLevel -= drainRate * Time.deltaTime / 4;

            drainTimer -= Time.deltaTime;
            if (drainTimer <= 0)
            {
                drainTimer = UnityEngine.Random.Range(1f, 5f);
                drainRate = UnityEngine.Random.Range(0.0625f, 0.25f);
            }

            switch (_heldButton)
            {
                case 0:
                    _rodLevel += Time.deltaTime / 2;
                    if (_rodLevel > 1)
                        _rodLevel = 1;
                    break;
                case 1:
                    _rodLevel -= Time.deltaTime / 2;
                    if (_rodLevel < 0)
                        _rodLevel = 0;
                    break;
                default:
                    break;
            }

            if (_heatLevel <= 0)
            {
                _heatLevel = 0;
                _module.HandleStrike();
                _module.HandlePass();
                yield break;
            }

            if (_heatLevel >= 1)
            {
                _heatLevel = 1;
                yield return LostCause();
                yield break;
            }

            yield return null;
        }
    }

    private IEnumerator ManageDial()
    {
        while (_isAlive)
        {
            float increment = Time.deltaTime;
            if (Mathf.Abs(_dialValue - _heatLevel) < increment)
                _dialValue = _heatLevel;
            else if (_dialValue < _heatLevel)
                _dialValue += increment;
            else //(dialValue > _heatLevel)
                _dialValue -= increment;
            Dial.localEulerAngles = new Vector3(-90, _dialValue * 170 + 95, 0);
            yield return null;
        }
    }

    private IEnumerator LostCause()
    {
        _isAlive = false;

        SetDelayInfinite(_module);
        _module.HandlePass();

        if (TwitchPlaysActive && !Application.isEditor)
        {
            _module.HandleStrike();
            yield return new WaitForSeconds(0.5f);
            Detonate();
            yield break;
        }

        float mult = 1;
        float time = 0;
        while (true)
        {
            yield return null;
            mult *= Mathf.Pow(1.5f, Time.deltaTime);
            time += Time.deltaTime * mult;

            if (time >= 64)
                time = time % 1 + 63;
            while (time > 1)
            {
                _module.HandleStrike();
                time--;
            }
        }
    }

    private void SetDelayInfinite(KMNeedyModule module)
    {
        module.ResetDelayMin = float.MaxValue;
        module.ResetDelayMax = float.MaxValue;
        try
        {
            Type needyType = Type.GetType("NeedyComponent, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null");

            needyType.GetField("ResetDelayMin").SetValue(GetComponent("NeedyComponent"), float.MaxValue);
            needyType.GetField("ResetDelayMax").SetValue(GetComponent("NeedyComponent"), float.MaxValue);
        }
        catch { }
    }

    private void Detonate()
    {
        Transform transform = this.transform;
        Transform parentTransform;
        KMBomb bomb = transform.GetComponentInParent<KMBomb>();
        if (bomb != null)
            parentTransform = bomb.transform;
        else
        {
            parentTransform = transform;
            while (parentTransform.transform.parent != null && parentTransform.GetComponent("Bomb") == null)
                parentTransform = parentTransform.parent;
        }

        Type bombType = Type.GetType("Bomb, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null");

        Type recordManager = Type.GetType("Assets.Scripts.Records.RecordManager, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null");
        Type gameRecord = Type.GetType("Assets.Scripts.Records.GameRecord, Assembly-CSharp, Version=0.0.0.0, Culture=neutral, PublicKeyToken=null");

        object currentRecord = recordManager
            .GetMethod("GetCurrentRecord", BindingFlags.Instance | BindingFlags.Public)
            .Invoke(recordManager
                .GetProperty("Instance", BindingFlags.Public | BindingFlags.Static)
                .GetValue(null, new object[0]), new object[0]);

        FieldInfo strikeField = gameRecord.GetField("Strikes", BindingFlags.Public | BindingFlags.Instance);
        IList strikes = (IList)strikeField.GetValue(currentRecord);
        strikes[strikes.Count - 1] = strikes[strikes.IndexOf(null) - 1];

        gameRecord.GetField("Result", BindingFlags.Public | BindingFlags.Instance).SetValue(currentRecord, 1);

        bombType.GetMethod("Detonate", BindingFlags.Instance | BindingFlags.Public).Invoke(parentTransform.GetComponent("Bomb"), new object[0]);
    }

#pragma warning disable 414
    private string TwitchHelpMessage = "'!{0} set 42%' to set the control rods to 42% raised. Values must be given in whole percentages.";
#pragma warning restore 414
    IEnumerator ProcessTwitchCommand(string command)
    {
        yield return null;

        command = command.ToLowerInvariant();
        string[] commands = command.Split(' ');
        if (commands.Length == 2 && commands[0] == "set" && commands[1].RegexMatch(@"^\d{1,3}%$"))
        {
            int value;

            if (!int.TryParse(commands[1].Substring(0, commands[1].Length - 1), out value) || value < 0 || value > 100)
            {
                yield return "sendtochaterror Invalid command.";
                yield break;
            }

            if (_rodLevel < value / 100f)
            {
                Buttons[0].OnInteract();
                yield return new WaitWhile(() => _rodLevel < value / 100f);
                Debug.Log(_rodLevel);
                Buttons[0].OnInteractEnded();
            }
            else if (_rodLevel > value / 100f)
            {
                Buttons[1].OnInteract();
                yield return new WaitWhile(() => _rodLevel > value / 100f);
                Debug.Log(value);
                Buttons[1].OnInteractEnded();
            }
            //slight cheat but whatever
            _rodLevel = value / 100f;
            yield return new WaitForSeconds(0.1f);
        }
        else
        {
            yield return "sendtochaterror Invalid command.";
            yield break;
        }
    }

    IEnumerator TwitchHandleForcedSolve()
    {
        yield return null;
        while (true)
        {
            _heatLevel = 0.5f;
            _rodLevel = 0.125f;
            yield return true;
        }
    }
}
