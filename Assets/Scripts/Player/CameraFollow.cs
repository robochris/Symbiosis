using System;
using UnityEngine;

namespace Shrunk
{
    public enum CameraMode
    {
        /// <summary>Behind and beside the character, turning with them.</summary>
        Shoulder,
        /// <summary>Through the character's eyes.</summary>
        FirstPerson,
        /// <summary>Pulled back and above at a fixed angle, so most of the room stays in view.</summary>
        TopDown,
        /// <summary>Behind the character like Shoulder, but further back and higher: the character is smaller and more of the room shows.</summary>
        Wide,
        /// <summary>Shoulder while exploring, easing back to Wide when a fight starts and further still for a boss.</summary>
        Auto
    }

    /// <summary>The game camera. Shoulder and first person turn with the player's look input; top-down stays fixed.</summary>
    public class CameraFollow : MonoBehaviour
    {
        public static CameraFollow Instance { get; private set; }

        public Transform target;
        public CameraMode mode = CameraMode.Auto;

        [Header("Shoulder")]
        [Tooltip("How far behind the character the camera sits.")]
        public float shoulderDistance = 5f;
        public float shoulderHeight = 1.9f;
        [Tooltip("Sideways offset, so the character doesn't cover the crosshair.")]
        public float shoulderSide = 0.9f;

        [Header("Wide (behind, further back and higher)")]
        public float wideDistance = 8f;
        public float wideHeight = 2f;
        [Tooltip("How far the view tilts down, in degrees.")]
        public float widePitch = 24f;

        [Header("Auto (Shoulder when quiet, Wide in a fight)")]
        [Tooltip("Seconds the view takes to ease out when a fight starts, and back in when it ends.")]
        public float autoEaseTime = 0.45f;
        [Tooltip("Extra metres back for a boss, on top of Wide.")]
        public float autoBossDistance = 3f;
        [Tooltip("Extra tilt down for a boss, in degrees.")]
        public float autoBossPitch = 5f;

        [Header("Squeezed against a wall")]
        [Tooltip("When a wall pushes the camera this close, the character is hidden so they don't fill the screen.")]
        public float hideBodyDistance = 1.1f;
        [Tooltip("Metres per second the camera backs out again once a wall is out of the way. Coming in is instant.")]
        public float backOutSpeed = 9f;
        [Tooltip("With a wall close behind, the camera also rises by up to this many metres and tips down, to look over the character's head instead of into their back.")]
        public float squeezeLift = 1.3f;
        public float squeezeTilt = 14f;

        /// <summary>Things standing in a room (pebbles, roots, pods) are on this layer: shots hit them, the camera looks past them.</summary>
        public const int DressingLayer = 2;

        [Header("First person")]
        public float eyeHeight = 1.55f;

        [Header("Looking (shoulder and first person)")]
        public float startPitch = 14f;
        [Tooltip("On: the view only turns left and right and stays at the start pitch. Off: you can also look up and down.")]
        public bool lockVertical = true;
        [Tooltip("How far you can look up (negative) and down, in degrees.")]
        public float minPitch = -25f;
        public float maxPitch = 55f;

        [Header("Top-down")]
        public float distance = 14f;
        [Tooltip("Tilt in degrees: 90 is straight down.")]
        [Range(25f, 90f)] public float pitch = 58f;
        public float yaw = 0f;

        [Header("Feel")]
        public float smoothTime = 0.1f;
        public float lookSmoothTime = 0.03f;
        public float shakeDecay = 6f;

        /// <summary>Direction the player is looking, in degrees. The character faces this way in look modes.</summary>
        public float LookYaw { get; private set; }
        public float LookPitch { get; private set; }
        public bool IsLookMode => mode != CameraMode.TopDown;
        /// <summary>How far the behind-the-character views are pulled back: 0 = Shoulder, 1 = Wide, 2 = boss. Auto eases between them.</summary>
        public float Pull { get; private set; }
        /// <summary>True while the character is hidden: first person, or the camera is squeezed right up against them.</summary>
        public bool BodyHidden => mode == CameraMode.FirstPerson || _squeezed;

        /// <summary>The order the camera button steps through.</summary>
        public static readonly CameraMode[] Order = { CameraMode.Auto, CameraMode.Shoulder, CameraMode.Wide, CameraMode.FirstPerson, CameraMode.TopDown };

        public static CameraMode After(CameraMode mode)
        {
            int index = Array.IndexOf(Order, mode);
            return Order[(index + 1) % Order.Length];
        }

        public static string NameOf(CameraMode mode)
        {
            switch (mode)
            {
                case CameraMode.Auto: return "Auto";
                case CameraMode.Shoulder: return "Shoulder";
                case CameraMode.Wide: return "Wide";
                case CameraMode.FirstPerson: return "First person";
                default: return "Top-down";
            }
        }
        public event Action<CameraMode> ModeChanged;

        static readonly RaycastHit[] Hits = new RaycastHit[16];

        Vector3 _focus;
        Vector3 _velocity;
        float _shake;
        float _pullVelocity;
        float _rigDistance;
        bool _squeezed;
        bool _snap = true;
        Renderer[] _targetRenderers;

        void Awake()
        {
            Instance = this;
        }

        void Start()
        {
            LookPitch = startPitch;
            if (target != null)
            {
                _focus = target.position;
                LookYaw = target.eulerAngles.y;
                _targetRenderers = target.GetComponentsInChildren<Renderer>(true);
            }
            ApplyMode();
            Apply();
        }

        /// <summary>Auto → shoulder → wide → first person → top-down → auto.</summary>
        public void CycleMode()
        {
            SetMode(After(mode));
        }

        public void SetMode(CameraMode newMode)
        {
            mode = newMode;
            if (target != null) LookYaw = target.eulerAngles.y;
            Pull = WantedPull();
            _pullVelocity = 0f;
            _squeezed = false;
            ApplyMode();
            Snap();
        }

        /// <summary>Call after adding or removing parts of the character, so first person hides them too.</summary>
        public void RefreshTargetRenderers()
        {
            if (target == null) return;
            _targetRenderers = target.GetComponentsInChildren<Renderer>(true);
            ShowBody();
        }

        void ApplyMode()
        {
            ShowBody();
            ModeChanged?.Invoke(mode);
        }

        // In first person, or jammed against a wall, the body would fill the screen, so it is hidden.
        void ShowBody()
        {
            if (_targetRenderers == null) return;
            bool show = !BodyHidden;
            foreach (var r in _targetRenderers) if (r != null) r.enabled = show;
        }

        // Where the behind-the-character views should sit right now.
        float WantedPull()
        {
            switch (mode)
            {
                case CameraMode.Wide: return 1f;
                case CameraMode.Auto:
                    var floors = FloorManager.Instance;
                    if (floors == null || !floors.IsLocked) return 0f;
                    return floors.Boss != null ? 2f : 1f;
                default: return 0f;
            }
        }

        /// <summary>Turns the view. Positive yaw is right, positive pitch is up.</summary>
        public void AddLook(float yawDegrees, float pitchDegrees)
        {
            LookYaw = Mathf.Repeat(LookYaw + yawDegrees, 360f);
            LookPitch = lockVertical ? startPitch : Mathf.Clamp(LookPitch - pitchDegrees, minPitch, maxPitch);
        }

        /// <summary>The world point under the crosshair: where shots should go in look modes.</summary>
        public Vector3 AimPoint(float maxDistance)
        {
            Vector3 origin = transform.position;
            Vector3 forward = transform.forward;

            // Ignore anything between the camera and the character.
            float skip = IsBehind ? _rigDistance : 0f;
            int count = Physics.RaycastNonAlloc(origin, forward, Hits, maxDistance, ~0, QueryTriggerInteraction.Ignore);
            float nearest = maxDistance;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].distance < skip || Hits[i].distance >= nearest) continue;
                if (target != null && Hits[i].collider.transform.IsChildOf(target)) continue;
                nearest = Hits[i].distance;
            }
            return origin + forward * nearest;
        }

        /// <summary>Jumps straight to the target with no glide, e.g. after a teleport.</summary>
        public void Snap()
        {
            if (target != null) _focus = target.position;
            _velocity = Vector3.zero;
            _snap = true;
            Apply();
        }

        public void Shake(float amount)
        {
            if (!GameSettings.ScreenShake) return;
            _shake = Mathf.Max(_shake, amount);
        }

        void LateUpdate()
        {
            if (target != null)
            {
                float smooth = IsLookMode ? lookSmoothTime : smoothTime;
                _focus = Vector3.SmoothDamp(_focus, target.position, ref _velocity, smooth);
            }
            _shake = Mathf.MoveTowards(_shake, 0f, shakeDecay * Time.deltaTime * Mathf.Max(_shake, 0.1f));
            Pull = Mathf.SmoothDamp(Pull, WantedPull(), ref _pullVelocity, autoEaseTime);
            Apply();
            ApplyShowcase();
        }

        [Header("Boss close-up")]
        [Tooltip("Seconds to fly to the boss's face, and back to the player.")]
        public float showcaseFlyIn = 0.5f, showcaseFlyOut = 0.55f;

        Transform _showcase;
        float _showcaseStart, _showcaseLength;

        /// <summary>True while the camera is away looking at a boss.</summary>
        public bool ShowingOff => _showcase != null && Time.unscaledTime < _showcaseStart + _showcaseLength;

        /// <summary>How far the camera is over to the close-up, 0 to 1.</summary>
        public float ShowcaseWeight { get; private set; }

        /// <summary>
        /// Flies the camera to a face for a moment, as a boss walks on: in, a hold, and back to the player, all in real
        /// time so it plays while the world is held still.
        /// </summary>
        /// <param name="slow">Above 1: the flight in and out takes that much longer (a first meeting).</param>
        public void Showcase(Transform subject, float seconds, float slow = 1f)
        {
            if (subject == null || seconds <= 0f) return;
            _showcase = subject;
            _showcaseStart = Time.unscaledTime;
            _showcaseSlow = Mathf.Max(1f, slow);
            _showcaseLength = Mathf.Max(seconds, (showcaseFlyIn + showcaseFlyOut) * _showcaseSlow + 0.2f);
        }

        float _showcaseSlow = 1f;

        void ApplyShowcase()
        {
            ShowcaseWeight = 0f;
            if (_showcase == null) return;
            float t = Time.unscaledTime - _showcaseStart;
            if (t >= _showcaseLength || !_showcase.gameObject.activeInHierarchy)
            {
                _showcase = null;
                return;
            }
            float into = Mathf.Clamp01(t / (showcaseFlyIn * _showcaseSlow)), back = Mathf.Clamp01((_showcaseLength - t) / (showcaseFlyOut * _showcaseSlow));
            float weight = Mathf.SmoothStep(0f, 1f, Mathf.Min(into, back));
            ShowcaseWeight = weight;

            // How big it is, from what it is drawn with: the face is near the top, the camera stands off by its size.
            Bounds bounds = new Bounds(_showcase.position + Vector3.up, Vector3.one);
            bool any = false;
            foreach (var shown in _showcase.GetComponentsInChildren<Renderer>())
            {
                if (shown is ParticleSystemRenderer || shown is LineRenderer || shown is TrailRenderer || !shown.enabled) continue;
                if (!any) { bounds = shown.bounds; any = true; }
                else bounds.Encapsulate(shown.bounds);
            }
            float size = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.y, bounds.extents.z), 0.6f, 6f);
            Vector3 face = new Vector3(bounds.center.x, bounds.min.y + bounds.size.y * 0.72f, bounds.center.z);

            // From the player's side of it, so it is looking this way, a little above its eyes.
            Vector3 toward = (target != null ? target.position : transform.position) - _showcase.position;
            toward.y = 0f;
            if (toward.sqrMagnitude < 0.01f) toward = _showcase.forward;
            toward.Normalize();
            Vector3 wanted = face + toward * (size * 2.1f + 1.6f) + Vector3.up * (size * 0.35f + 0.3f);
            // Never through a wall: in front of whatever is between the face and the spot.
            Vector3 line = wanted - face;
            float room = ClearDistance(face, line.normalized, line.magnitude);
            wanted = face + line.normalized * room;
            Quaternion look = Quaternion.LookRotation(face - wanted, Vector3.up);

            transform.SetPositionAndRotation(Vector3.Lerp(transform.position, wanted, weight), Quaternion.Slerp(transform.rotation, look, weight));
        }

        bool IsBehind => mode == CameraMode.Shoulder || mode == CameraMode.Wide || mode == CameraMode.Auto;

        void Apply()
        {
            Quaternion rotation;
            Vector3 position;

            switch (mode)
            {
                case CameraMode.FirstPerson:
                    rotation = Quaternion.Euler(LookPitch, LookYaw, 0f);
                    position = _focus + Vector3.up * eyeHeight + Quaternion.Euler(0f, LookYaw, 0f) * Vector3.forward * 0.15f;
                    break;

                case CameraMode.Shoulder:
                case CameraMode.Wide:
                case CameraMode.Auto:
                    // One rig for all three. Pull 0 is Shoulder: close, level, off to one side so the character doesn't
                    // cover the crosshair. Pull 1 is Wide: further back, tilted down and centred, since from that high the
                    // character sits below the crosshair anyway. Past 1 is the boss view: further and steeper again.
                    float wide = Mathf.Clamp01(Pull), boss = Mathf.Clamp01(Pull - 1f);
                    rotation = Quaternion.Euler(LookPitch + (widePitch - startPitch) * wide + autoBossPitch * boss, LookYaw, 0f);
                    Vector3 pivot = _focus + Vector3.up * Mathf.Lerp(shoulderHeight, wideHeight, wide);
                    _pivot = pivot;
                    Vector3 offset = rotation * new Vector3(shoulderSide * (1f - wide), 0f,
                        -(Mathf.Lerp(shoulderDistance, wideDistance, wide) + autoBossDistance * boss));
                    // In past a wall at once, so the view never ends up inside it; back out gently, so it doesn't lurch.
                    float clear = ClearDistance(pivot, offset.normalized, offset.magnitude);
                    _rigDistance = clear < _rigDistance || _snap ? clear : Mathf.MoveTowards(_rigDistance, clear, backOutSpeed * Time.deltaTime);
                    _snap = false;
                    float squeeze = 1f - Mathf.Clamp01(_rigDistance / offset.magnitude);
                    position = pivot + offset.normalized * _rigDistance + Vector3.up * (squeezeLift * squeeze);
                    rotation *= Quaternion.Euler(squeezeTilt * squeeze, 0f, 0f);

                    // Backed into a corner the camera ends up inside the character: hide them until there is room again.
                    bool squeezed = _squeezed ? _rigDistance < hideBodyDistance + 0.3f : _rigDistance < hideBodyDistance;
                    if (squeezed != _squeezed)
                    {
                        _squeezed = squeezed;
                        ShowBody();
                    }
                    break;

                default:
                    rotation = Quaternion.Euler(pitch, yaw, 0f);
                    position = _focus - rotation * Vector3.forward * distance;
                    break;
            }

            if (_shake > 0.001f) position += rotation * (Vector3)UnityEngine.Random.insideUnitCircle * _shake;
            transform.SetPositionAndRotation(position, rotation);
            HideBlockers(IsBehind ? _pivot : position, position);
        }

        static bool InRun => FloorManager.Instance != null;

        Vector3 _pivot;
        static readonly RaycastHit[] Blockers = new RaycastHit[24];
        readonly System.Collections.Generic.HashSet<Renderer> _blocking = new System.Collections.Generic.HashSet<Renderer>();

        // One thing faded out of the way: what it was drawn with, and how far it has faded.
        class Faded
        {
            public Material[] materials;
            public Color colour;
            public float alpha = 1f;
        }
        readonly System.Collections.Generic.Dictionary<Renderer, Faded> _faded = new System.Collections.Generic.Dictionary<Renderer, Faded>();
        readonly System.Collections.Generic.List<Renderer> _done = new System.Collections.Generic.List<Renderer>();
        static MaterialPropertyBlock _block;

        [Tooltip("How see-through something in the way of the camera gets.")]
        [Range(0f, 1f)] public float fadedAlpha = 0.3f;
        [Tooltip("How quickly it fades out and back, in full fades a second.")]
        public float fadeSpeed = 7f;

        /// <summary>How many things are faded right now because they are between the camera and the character.</summary>
        public int HiddenBlockers
        {
            get
            {
                int count = 0;
                foreach (var pair in _faded) if (_blocking.Contains(pair.Key)) count++;
                return count;
            }
        }

        /// <summary>True while this renderer is drawn see-through because it is in the way.</summary>
        public bool IsFaded(Renderer renderer) => renderer != null && _faded.ContainsKey(renderer);

        // Anything solid between the character and the camera, other than the room itself and other characters, fades
        // to see-through while it is there, and back the moment it is not. The room's walls never need it: the camera
        // stays inside the room (see ClearDistance).
        void HideBlockers(Vector3 from, Vector3 to)
        {
            _blocking.Clear();
            Vector3 line = to - from;
            float length = line.magnitude;
            var assets = GameAssets.Instance;
            Material fade = assets != null ? assets.faded : null;
            if (seeThroughWalls && InRun && fade != null && length > 0.6f)
            {
                int count = Physics.SphereCastNonAlloc(from, 0.45f, line / length, Blockers, length, ~0, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    Collider blocker = Blockers[i].collider;
                    if (blocker.GetComponent<Room>() != null || blocker.GetComponentInParent<Health>() != null) continue;
                    foreach (var shown in blocker.GetComponentsInChildren<Renderer>())
                    {
                        if (shown is ParticleSystemRenderer || shown is LineRenderer || shown is TrailRenderer) continue;
                        _blocking.Add(shown);
                        if (_faded.ContainsKey(shown)) continue;
                        var was = new Faded { materials = shown.sharedMaterials, colour = Color.white };
                        Material first = was.materials.Length > 0 ? was.materials[0] : null;
                        if (first != null && first.HasProperty("_BaseColor")) was.colour = first.GetColor("_BaseColor");
                        _faded.Add(shown, was);
                        var swapped = new Material[was.materials.Length];
                        for (int m = 0; m < swapped.Length; m++) swapped[m] = fade;
                        shown.sharedMaterials = swapped;
                    }
                }
            }

            if (_block == null) _block = new MaterialPropertyBlock();
            _done.Clear();
            foreach (var pair in _faded)
            {
                Renderer shown = pair.Key;
                Faded was = pair.Value;
                if (shown == null)
                {
                    _done.Add(shown);
                    continue;
                }
                float target = _blocking.Contains(shown) ? fadedAlpha : 1f;
                was.alpha = Mathf.MoveTowards(was.alpha, target, fadeSpeed * Time.unscaledDeltaTime);
                if (target >= 1f && was.alpha >= 1f)
                {
                    shown.SetPropertyBlock(null);
                    shown.sharedMaterials = was.materials;
                    _done.Add(shown);
                    continue;
                }
                Color colour = was.colour;
                colour.a = was.alpha;
                _block.Clear();
                _block.SetColor("_BaseColor", colour);
                shown.SetPropertyBlock(_block);
            }
            foreach (var gone in _done) _faded.Remove(gone);
        }

        void OnDisable()
        {
            foreach (var pair in _faded)
            {
                if (pair.Key == null) continue;
                pair.Key.SetPropertyBlock(null);
                pair.Key.sharedMaterials = pair.Value.materials;
            }
            _faded.Clear();
        }

        [Tooltip("On, things in a room that get between the camera and the character (a pebble, a root, a shut door) fade see-through and the view stays put. The room's own walls always bring the camera in.")]
        public bool seeThroughWalls = true;

        // Pulls the camera in front of the room's walls and ceiling, so it never sees out of the room it is in: no
        // looking into the next room, and nothing outside the map. Anything else in the way is faded instead.
        float ClearDistance(Vector3 from, Vector3 direction, float wanted)
        {
            int count = Physics.SphereCastNonAlloc(from, 0.3f, direction, Hits, wanted, ~(1 << DressingLayer), QueryTriggerInteraction.Ignore);
            float nearest = wanted;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].distance >= nearest) continue;
                if (Hits[i].collider.GetComponentInParent<Health>() != null) continue; // characters don't block the camera
                // In a run only the room's walls push the view in; whatever else is in the way fades (see HideBlockers).
                if (seeThroughWalls && InRun && Hits[i].collider.GetComponent<Room>() == null) continue;
                nearest = Hits[i].distance;
            }
            return Mathf.Max(nearest, 0.4f);
        }
    }
}
