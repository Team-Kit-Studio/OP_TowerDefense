using Godot;
using System.Collections.Generic;

/// <summary>
/// Переводчик «состояние игрока → анимация».
/// Игрок сообщает только скорость и наличие опоры, а этот узел решает,
/// какой клип проиграть: покой, шаг, бег или прыжок.
/// Клипы назначаются перетаскиванием .res файлов в поля инспектора.
/// </summary>
public partial class PlayerAnimator : Node
{
    /// <summary>
    /// Путь к AnimationPlayer. По умолчанию он лежит рядом, под узлом Player.
    /// У того AnimationPlayer свойство Root Node должно указывать на ../Model.
    /// </summary>
    [Export]
    public NodePath TargetPath = "../AnimationPlayer";

    /// <summary>
    /// Имя библиотеки, под которым клипы регистрируются в AnimationPlayer.
    /// Полное имя клипа получается вида kaykit/idle.
    /// </summary>
    [Export]
    public string LibraryName = "kaykit";

    /// <summary>Длительность плавного перехода между клипами, в секундах.</summary>
    [Export(PropertyHint.Range, "0,0.5,0.01")]
    public float Blend = 0.15f;

    /// <summary>
    /// Скорость в м/с, начиная с которой считается, что игрок бежит, а не идёт.
    /// Должна лежать между WalkSpeed и SprintSpeed игрока.
    /// </summary>
    [Export(PropertyHint.Range, "1,15,0.1")]
    public float RunThreshold = 5.2f;

    [ExportGroup("Клипы — перетащи сюда .res файлы анимаций")]

    /// <summary>Клип покоя. Зацикливается автоматически.</summary>
    [Export] public Animation IdleAnimation;

    /// <summary>Клип шага. Зацикливается автоматически.</summary>
    [Export] public Animation WalkAnimation;

    /// <summary>Клип бега. Зацикливается автоматически.</summary>
    [Export] public Animation RunAnimation;

    /// <summary>Клип прыжка. Проигрывается один раз, пока игрок в воздухе.</summary>
    [Export] public Animation JumpAnimation;

    /// <summary>Клип удара. Необязательный, вызывается через PlayAction("attack").</summary>
    [Export] public Animation AttackAnimation;

    /// <summary>Клип смерти. Необязательный, вызывается через PlayDeath().</summary>
    [Export] public Animation DeathAnimation;

    private AnimationPlayer _player;
    private readonly HashSet<string> _slots = new HashSet<string>();  // какие клипы реально назначены
    private string _current = "";     // текущий клип, чтобы не перезапускать его каждый кадр
    private bool _oneShot;            // идёт разовое действие (удар), locomotion его не перебивает
    private bool _locked;             // смерть: переключение анимаций заблокировано

    /// <summary>
    /// Собирает из назначенных клипов собственную библиотеку с короткими именами,
    /// подключает её к AnimationPlayer и подгоняет пути костей под скелет модели.
    /// </summary>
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

        if (_slots.Count == 0)
            GD.PushWarning("PlayerAnimator: не назначен ни один клип — заполни поля в инспекторе узла Animator");

        // Пересоздаём библиотеку, чтобы повторный запуск не ругался на дубликат.
        if (_player.HasAnimationLibrary(LibraryName))
            _player.RemoveAnimationLibrary(LibraryName);

        _player.AddAnimationLibrary(LibraryName, library);
        RetargetLibrary(library);

        _player.AnimationFinished += OnAnimationFinished;
        Play("idle", true);
    }

    /// <summary>Отписываемся от сигнала, чтобы не осталось висящей ссылки.</summary>
    public override void _ExitTree()
    {
        if (_player != null)
            _player.AnimationFinished -= OnAnimationFinished;
    }

    /// <summary>
    /// Главный метод. Игрок вызывает его каждый физический кадр.
    /// speed — горизонтальная скорость в м/с, onFloor — стоит ли игрок на земле.
    /// </summary>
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
            // Подгоняем темп анимации под реальную скорость, чтобы ноги не скользили.
            _player.SpeedScale = Mathf.Clamp(speed / RunThreshold, 0.8f, 1.6f);
        }
        else
        {
            Play("walk");
            _player.SpeedScale = Mathf.Clamp(speed / 3.0f, 0.6f, 1.5f);
        }
    }

    /// <summary>
    /// Разовое действие поверх движения: "attack" или другой назначенный клип.
    /// После окончания анимации игрок автоматически вернётся к покою или ходьбе.
    /// </summary>
    public void PlayAction(string slot)
    {
        if (_player == null || _locked || !_slots.Contains(slot))
            return;

        _oneShot = true;
        _player.SpeedScale = 1.0f;
        Play(slot, true);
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

    /// <summary>
    /// Кладёт клип в библиотеку под коротким именем и задаёт режим зацикливания.
    /// Пустые поля просто пропускаются — незаполненный Attack не ошибка.
    /// </summary>
    private void AddClip(AnimationLibrary library, string slot, Animation animation, bool loop)
    {
        if (animation == null)
            return;

        animation.LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None;
        library.AddAnimation(slot, animation);
        _slots.Add(slot);
    }

    /// <summary>
    /// Запускает клип с кроссфейдом. Повторный вызов того же клипа игнорируется,
    /// иначе анимация перезапускалась бы каждый кадр и персонаж дёргался на месте.
    /// </summary>
    private void Play(string slot, bool force = false)
    {
        if (!_slots.Contains(slot))
            return;

        if (!force && _current == slot)
            return;

        _current = slot;
        _player.Play(LibraryName + "/" + slot, Blend);
    }

    /// <summary>Разовое действие закончилось — разрешаем locomotion снова работать.</summary>
    private void OnAnimationFinished(StringName animationName)
    {
        if (!_oneShot)
            return;

        _oneShot = false;
        _current = "";
    }

    /// <summary>
    /// Переписывает адреса костных треков под реальный скелет модели.
    /// Нужно, потому что анимации KayKit лежат отдельно от персонажа и путь
    /// до скелета в файле анимаций может отличаться от пути в модели игрока.
    /// </summary>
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

                // Нет двоеточия — это трек обычной ноды, его не трогаем.
                if (separator < 0)
                    continue;

                string boneName = trackPath.Substring(separator + 1);
                animation.TrackSetPath(i, new NodePath(skeletonPath + ":" + boneName));
            }
        }
    }

    /// <summary>Ищет первый Skeleton3D в поддереве узла — обход в глубину.</summary>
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