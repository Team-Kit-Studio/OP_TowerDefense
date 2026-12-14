using Godot;
using System.Collections.Generic;

/// <summary>
/// Переводчик «состояние персонажа → анимация» для игрока и врагов.
/// Пороги ходьбы/бега умножаются на масштаб владельца, чтобы анимации
/// переключались корректно при любом Scale корня.
/// </summary>
public partial class PlayerAnimator : Node
{
    [ExportSubgroup("Путь к AnimationPlayer, у того Root Node = ../Model")]
    [Export] public NodePath TargetPath = "../AnimationPlayer";

    [ExportSubgroup("Имя библиотеки: полное имя клипа вида kaykit/idle")]
    [Export] public string LibraryName = "kaykit";

    [ExportSubgroup("Плавный переход между клипами, сек")]
    [Export(PropertyHint.Range, "0,0.5,0.01")]
    public float Blend = 0.15f;

    [ExportSubgroup("Скорость, с которой считается бег")]
    [Export(PropertyHint.Range, "1,15,0.1")]
    public float RunThreshold = 5.2f;

    [ExportSubgroup("Скорость обычной ходьбы (анимация x1)")]
    [Export(PropertyHint.Range, "1,40,0.1")]
    public float WalkReferenceSpeed = 4.5f;

    [ExportGroup("Клипы — перетащи сюда .res файлы анимаций")]

    [Export] public Animation IdleAnimation;
    [Export] public Animation WalkAnimation;
    [Export] public Animation RunAnimation;
    [Export] public Animation JumpAnimation;
    [Export] public Animation AttackAnimation;
    [Export] public Animation DeathAnimation;
    [Export] public Animation HitAnimation;
    [Export] public Animation SlashAnimation;
    [Export] public Animation ThrustAnimation;

    private AnimationPlayer _player;
    private readonly HashSet<string> _slots = new HashSet<string>();
    private string _current = "";
    private bool _oneShot;
    private bool _locked;

    public override void _Ready()
    {
        _player = GetNodeOrNull<AnimationPlayer>(TargetPath);
        if (_player == null)
        {
            GD.PushWarning("PlayerAnimator: AnimationPlayer не найден по пути " + TargetPath);
            return;
        }

        // Пороги берём от масштаба владельца (корень персонажа — родитель).
        Node3D owner = GetParent() as Node3D;
        float s = owner != null ? owner.Scale.X : 1.0f;

        RunThreshold *= s;
        WalkReferenceSpeed *= s;

        AnimationLibrary library = new AnimationLibrary();
        AddClip(library, "idle", IdleAnimation, true);
        AddClip(library, "walk", WalkAnimation, true);
        AddClip(library, "run", RunAnimation, true);
        AddClip(library, "jump", JumpAnimation, false);
        AddClip(library, "attack", AttackAnimation, false);
        AddClip(library, "death", DeathAnimation, false);
        AddClip(library, "hit", HitAnimation, false);
        AddClip(library, "slash", SlashAnimation, false);
        AddClip(library, "thrust", ThrustAnimation, false);

        if (_slots.Count == 0)
            GD.PushWarning("PlayerAnimator: не назначен ни один клип");

        if (_player.HasAnimationLibrary(LibraryName))
            _player.RemoveAnimationLibrary(LibraryName);

        List<StringName> existing = new List<StringName>();
        foreach (StringName libName in _player.GetAnimationLibraryList())
            existing.Add(libName);

        foreach (StringName libName in existing)
        {
            if (libName.ToString() != LibraryName)
                _player.RemoveAnimationLibrary(libName);
        }

        RetargetLibrary(library);
        foreach (StringName animationName in library.GetAnimationList())
            NormalizeRotations(library.GetAnimation(animationName));

        _player.AddAnimationLibrary(LibraryName, library);

        _player.AnimationFinished += OnAnimationFinished;
        Play("idle", true);
    }

    public override void _ExitTree()
    {
        if (_player != null)
            _player.AnimationFinished -= OnAnimationFinished;
    }

    public void UpdateLocomotion(float speed, bool onFloor)
    {
        if (_player == null || _locked || _oneShot)
            return;

        if (!onFloor)
        {
            Play("jump");
            return;
        }

        if (speed < 0.15f)
        {
            Play("idle");
            _player.SpeedScale = 1.0f;
        }
        else if (speed >= RunThreshold)
        {
            Play("run");
            _player.SpeedScale = Mathf.Clamp(speed / RunThreshold, 0.8f, 1.6f);
        }
        else
        {
            Play("walk");
            _player.SpeedScale = Mathf.Clamp(speed / WalkReferenceSpeed, 0.6f, 1.4f);
        }
    }

    public void PlayAction(string slot)
    {
        if (_player == null || _locked || !_slots.Contains(slot))
            return;

        _oneShot = true;
        _player.SpeedScale = 1.0f;
        Play(slot, true);
    }

    public void PlayHit()
    {
        PlayAction("hit");
    }

    public void PlaySlash()
    {
        PlayAction("slash");
    }

    public void PlayThrust()
    {
        PlayAction("thrust");
    }

    public bool HasAttack(int kind)
    {
        return _slots.Contains(kind == 0 ? "slash" : "thrust");
    }

    /// <summary>Занят разовым действием или смертью — поверх нельзя накладывать позу удержания.</summary>
    public bool IsBusy
    {
        get { return _oneShot || _locked; }
    }

    public void PlayDeath()
    {
        if (_player == null)
            return;

        _locked = true;
        _oneShot = false;
        _player.SpeedScale = 1.0f;
        Play("death", true);
    }

    public void ResetLock()
    {
        _locked = false;
        _oneShot = false;
        _current = "";
        Play("idle", true);
    }

    private void AddClip(AnimationLibrary library, string slot, Animation animation, bool loop)
    {
        if (animation == null)
            return;

        Animation copy = (Animation)animation.Duplicate();
        copy.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;

        library.AddAnimation(slot, copy);
        _slots.Add(slot);
    }

    private void Play(string slot, bool force = false)
    {
        if (!_slots.Contains(slot))
            return;

        if (!force && _current == slot)
            return;

        _current = slot;
        _player.Play(LibraryName + "/" + slot, Blend);
    }

    private void OnAnimationFinished(StringName animationName)
    {
        if (_oneShot)
        {
            _oneShot = false;
            _current = "";
        }
    }

    /// <summary>Ретаргет только костных дорожек: value-дорожки (visible и т.п.) не трогаем.</summary>
    private void RetargetLibrary(AnimationLibrary library)
    {
        Node root = _player.GetNodeOrNull<Node>(_player.RootNode);
        if (root == null)
            root = GetParent();

        if (root == null)
            return;

        Skeleton3D skeleton = FindSkeleton(root);
        if (skeleton == null)
            return;

        string skeletonPath = root.GetPathTo(skeleton).ToString();

        foreach (StringName animationName in library.GetAnimationList())
        {
            Animation animation = library.GetAnimation(animationName);
            for (int i = 0; i < animation.GetTrackCount(); i++)
            {
                Animation.TrackType type = animation.TrackGetType(i);
                if (type != Animation.TrackType.Position3D &&
                    type != Animation.TrackType.Rotation3D &&
                    type != Animation.TrackType.Scale3D)
                    continue;

                string trackPath = animation.TrackGetPath(i).ToString();
                int separator = trackPath.IndexOf(':');

                if (separator < 0)
                    continue;

                string boneName = trackPath.Substring(separator + 1);
                animation.TrackSetPath(i, new NodePath(skeletonPath + ":" + boneName));
            }
        }
    }

    /// <summary>Нормализует кватернионы поворотных дорожек: битый ключ схлопывает меш.</summary>
    private static void NormalizeRotations(Animation animation)
    {
        for (int i = 0; i < animation.GetTrackCount(); i++)
        {
            if (animation.TrackGetType(i) != Animation.TrackType.Rotation3D)
                continue;

            int count = animation.TrackGetKeyCount(i);
            for (int k = 0; k < count; k++)
            {
                Quaternion rotation = animation.TrackGetKeyValue(i, k).AsQuaternion();

                if (rotation.LengthSquared() < 0.000001f)
                    animation.TrackSetKeyValue(i, k, Quaternion.Identity);
                else
                    animation.TrackSetKeyValue(i, k, rotation.Normalized());
            }
        }
    }

    private static Skeleton3D FindSkeleton(Node node)
    {
        if (node is Skeleton3D skeleton)
            return skeleton;

        foreach (Node child in node.GetChildren())
        {
            Skeleton3D found = FindSkeleton(child);
            if (found != null)
                return found;
        }

        return null;
    }
}