using Godot;
using System.Collections.Generic;

/// <summary>
/// Переводчик «состояние игрока → анимация».
/// Игрок сообщает только скорость и наличие опоры, а этот узел решает,
/// какой клип проиграть. Клипы назначаются перетаскиванием .res в инспекторе.
/// </summary>
public partial class PlayerAnimator : Node
{
    /// <summary>
    /// Путь к AnimationPlayer. У того Root Node должен указывать на ../Model.
    /// </summary>
    [Export] public NodePath TargetPath = "../AnimationPlayer";

    /// <summary>Имя библиотеки. Полное имя клипа получается вида kaykit/idle.</summary>
    [Export] public string LibraryName = "kaykit";

    /// <summary>Длительность плавного перехода между клипами, секунды.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")]
    public float Blend = 0.15f;

    /// <summary>Скорость, начиная с которой игрок считается бегущим.</summary>
    [Export(PropertyHint.Range, "1,15,0.1")]
    public float RunThreshold = 5.2f;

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

        _player.AddAnimationLibrary(LibraryName, library);
        RetargetLibrary(library);

        _player.AnimationFinished += OnAnimationFinished;
        Play("idle", true);
    }

    public override void _ExitTree()
    {
        if (_player != null)
            _player.AnimationFinished -= OnAnimationFinished;
    }

    /// <summary>Игрок вызывает каждый физический кадр, в том числе для чужих игроков.</summary>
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
            _player.SpeedScale = Mathf.Clamp(speed / 3.0f, 0.6f, 1.5f);
        }
    }

    /// <summary>Разовое действие поверх движения.</summary>
    public void PlayAction(string slot)
    {
        if (_player == null || _locked || !_slots.Contains(slot))
            return;

        _oneShot = true;
        _player.SpeedScale = 1.0f;
        Play(slot, true);
    }

    /// <summary>Реакция на урон.</summary>
    public void PlayHit()
    {
        PlayAction("hit");
    }

    /// <summary>Рубящий удар — свой клип, играется один раз.</summary>
    public void PlaySlash()
    {
        PlayAction("slash");
    }

    /// <summary>Колющий удар — свой клип, играется один раз.</summary>
    public void PlayThrust()
    {
        PlayAction("thrust");
    }

    /// <summary>Есть ли назначенный клип удара.</summary>
    public bool HasAttack(int kind)
    {
        return _slots.Contains(kind == 0 ? "slash" : "thrust");
    }

    /// <summary>Смерть: проигрывает клип и блокирует возврат к ходьбе.</summary>
    public void PlayDeath()
    {
        if (_player == null)
            return;

        _locked = true;
        _oneShot = false;
        _player.SpeedScale = 1.0f;
        Play("death", true);
    }

    /// <summary>Снимает блокировку смерти — для возрождения.</summary>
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

        animation.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        library.AddAnimation(slot, animation);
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
        if (!_oneShot)
            return;

        _oneShot = false;
        _current = "";
    }

    /// <summary>Подгоняет адреса костных треков под реальный скелет модели.</summary>
    private void RetargetLibrary(AnimationLibrary library)
    {
        Node root = _player.GetNodeOrNull<Node>(_player.RootNode);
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
                // Путь костного трека выглядит как "Skeleton3D:Hips".
                string trackPath = animation.TrackGetPath(i).ToString();
                int separator = trackPath.IndexOf(':');

                if (separator < 0)
                    continue;

                string boneName = trackPath.Substring(separator + 1);
                animation.TrackSetPath(i, new NodePath(skeletonPath + ":" + boneName));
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