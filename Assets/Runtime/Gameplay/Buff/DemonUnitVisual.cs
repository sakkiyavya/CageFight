using System.Collections.Generic;
using UnityEngine;

/// <summary>在同一个兵种材质上叠加愤怒、赤炉和倒冠表现，碰撞体和格子占用不参与变形。</summary>
internal sealed class DemonUnitVisual : MonoBehaviour
{
    private static readonly int State = Shader.PropertyToID("_DemonState");
    private static readonly int SpriteBounds = Shader.PropertyToID("_DemonBounds");
    private static Material _conditionMaterial;

    private readonly List<DemonFieldBuff> _fields = new List<DemonFieldBuff>(2);
    private SpriteRenderer _body;
    private GameObjectProperty _unit;
    private Material _originalMaterial;
    private MaterialPropertyBlock _properties;
    private Sprite _sprite;
    private Vector4 _bounds;
    private int _angerLayers;
    private float _angerVisible;
    private float _fireVisible;
    private float _chaosVisible;
    private float _seed;
    private bool _fire;

    internal static DemonUnitVisual For(GameObjectProperty unit)
    {
        if (unit.TryGetComponent(out DemonUnitVisual visual)) return visual;
        return unit.gameObject.AddComponent<DemonUnitVisual>();
    }

    internal static void SetAnger(GameObjectProperty unit, int layers)
    {
        if (!unit) return;
        if (!unit.TryGetComponent(out DemonUnitVisual visual))
        {
            if (layers <= 0 || !unit.gameObject.activeInHierarchy) return;
            visual = For(unit);
        }
        visual._angerLayers = layers;
        if (layers > 0) visual.enabled = true;
    }

    private void Awake()
    {
        _unit = GetComponent<GameObjectProperty>();
        if (!TryGetComponent(out _body)) _body = GetComponentInChildren<SpriteRenderer>();
        _properties = new MaterialPropertyBlock();
        _seed = Mathf.Repeat(GetInstanceID() * .713f, 19f);
        if (!_conditionMaterial)
            _conditionMaterial = Resources.Load<Material>("CombatStatus/Demon Condition");
    }

    internal bool AddField(DemonFieldBuff source)
    {
        if (_fields.Contains(source)) return true;
        _fields.Add(source);
        SyncFields();
        enabled = true;
        return true;
    }

    internal bool RemoveField(DemonFieldBuff source)
    {
        if (!_fields.Remove(source)) return false;
        SyncFields();
        return true;
    }

    private void SyncFields()
    {
        _fire = false;
        _unit.CrownConfused = false;
        foreach (var field in _fields)
        {
            if (!field) continue;
            if (field.Chaos) _unit.CrownConfused = true;
            else _fire = true;
        }
    }

    private void LateUpdate()
    {
        if (_unit.isDead)
        {
            RestoreMaterial();
            return;
        }

        float angerTarget = 1f - Mathf.Pow(.72f, _angerLayers);
        _angerVisible = Mathf.MoveTowards(_angerVisible, angerTarget, Time.deltaTime * 3f);
        _fireVisible = Mathf.MoveTowards(_fireVisible, _fire ? 1f : 0f, Time.deltaTime * 6f);
        _chaosVisible = Mathf.MoveTowards(_chaosVisible, _unit.CrownConfused ? 1f : 0f, Time.deltaTime * 6f);
        if (_angerVisible + _fireVisible + _chaosVisible <= .001f && _fields.Count == 0 && _angerLayers == 0)
        {
            enabled = false;
            return;
        }
        if (!_conditionMaterial || !_body || !_body.sprite) return;

        if (_body.sharedMaterial != _conditionMaterial)
        {
            _originalMaterial = _body.sharedMaterial;
            _body.sharedMaterial = _conditionMaterial;
        }

        if (_sprite != _body.sprite)
        {
            _sprite = _body.sprite;
            Bounds b = _sprite.bounds;
            _bounds = new Vector4(b.min.x, b.min.y, Mathf.Max(.001f, b.size.x), Mathf.Max(.001f, b.size.y));
        }
        _body.GetPropertyBlock(_properties);
        _properties.SetVector(State, new Vector4(_angerVisible, _fireVisible, _chaosVisible, _seed));
        _properties.SetVector(SpriteBounds, _bounds);
        _body.SetPropertyBlock(_properties);
    }

    private void RestoreMaterial()
    {
        if (!_body || !_conditionMaterial || _body.sharedMaterial != _conditionMaterial) return;
        _body.sharedMaterial = _originalMaterial;
        _originalMaterial = null;
        _body.GetPropertyBlock(_properties);
        _properties.SetVector(State, Vector4.zero);
        _body.SetPropertyBlock(_properties);
    }

    private void OnDisable()
    {
        RestoreMaterial();
        _fields.Clear();
        if (_unit) _unit.CrownConfused = false;
        _fire = false;
        _angerLayers = 0;
        _angerVisible = _fireVisible = _chaosVisible = 0f;
    }
}
