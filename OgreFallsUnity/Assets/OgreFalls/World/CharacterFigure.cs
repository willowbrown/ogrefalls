using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace OgreFalls.World
{
    /// <summary>One character model as imported (a .glb from Assets/OgreFalls/Characters) and its animation clips.</summary>
    [System.Serializable]
    public sealed class CharacterModel
    {
        public string key;
        public GameObject prefab;
        public AnimationClip[] clips;
    }

    /// <summary>
    /// An animated character in the world, as in the raylib game's CharacterModels.cs: the model scaled to stand a given
    /// height with its feet at the origin, clothes recoloured, and idle and walk blended by how fast it moves. The walk
    /// is timed by distance (one stride cycle every 1.5 x height), so the feet keep pace with the ground.
    /// </summary>
    sealed class CharacterFigure
    {
        public readonly GameObject Root;
        readonly Renderer[] renderers;
        readonly float height;
        PlayableGraph graph;
        AnimationMixerPlayable mixer;
        AnimationClipPlayable idle, walk, attack;
        readonly float idleLength, walkLength, attackLength;
        float phase, amp, idleTime;
        bool visible = true;
        readonly GameObject inst;

        /// <param name="isLong">A beast longer than tall: sized so its height or 0.55 of its length is the height asked for.</param>
        public CharacterFigure(CharacterModel model, float height, (string mat, Color32 col)[] wear, Color32? tint = null, bool isLong = false)
        {
            this.height = height;
            Root = new GameObject(model.key);
            inst = Object.Instantiate(model.prefab, Root.transform, false);
            inst.name = "Model";
            Recolour(inst, wear, tint);

            var animator = inst.GetComponentInChildren<Animator>(true);
            if (animator == null) animator = inst.AddComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var idleClip = FindClip(model.clips, "Idle", "Walk");
            var walkClip = FindClip(model.clips, "Walk", "Run");
            var attackClip = FindClip(model.clips, "SwordSlash", "Sword_Slash", "Weapon", "Attack", "Dagger_Attack", "Punch", "Headbutt");
            if (idleClip != null) idleClip.SampleAnimation(animator.gameObject, 0f);

            // Stand it the right height with its feet on the ground, measured in its idle pose.
            var b = Measure(inst);
            float tall = isLong ? Mathf.Max(b.size.y, Mathf.Max(b.size.x, b.size.z) * 0.55f) : b.size.y;
            float s = tall > 1e-4f ? height / tall : 1f;
            inst.transform.localScale *= s;
            inst.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
            renderers = inst.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
                if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;

            if (idleClip == null && walkClip == null) return;
            graph = PlayableGraph.Create("Figure " + model.key);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
            mixer = AnimationMixerPlayable.Create(graph, 3);
            output.SetSourcePlayable(mixer);
            idle = AnimationClipPlayable.Create(graph, idleClip != null ? idleClip : walkClip);
            walk = AnimationClipPlayable.Create(graph, walkClip != null ? walkClip : idleClip);
            attack = AnimationClipPlayable.Create(graph, attackClip != null ? attackClip : idle.GetAnimationClip());
            idleLength = Mathf.Max(idle.GetAnimationClip().length, 1e-3f);
            walkLength = Mathf.Max(walk.GetAnimationClip().length, 1e-3f);
            attackLength = attackClip != null ? Mathf.Min(attackClip.length, 0.9f) : 0f;
            graph.Connect(idle, 0, mixer, 0);
            graph.Connect(walk, 0, mixer, 1);
            graph.Connect(attack, 0, mixer, 2);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 0f);
            mixer.SetInputWeight(2, 0f);
            graph.Play();
        }

        /// <summary>
        /// Puts something in the figure's hand, as the raylib game does: its length a share of the figure's height,
        /// held at its grip point, turned in the hand bone's frame.
        /// </summary>
        public void Hold(CharacterModel item, HeldItem held)
        {
            if (item == null || item.prefab == null || held == null) return;
            var bone = FindBone(inst.transform, held.Bone);
            if (bone == null) return;
            var holder = new GameObject("Held " + item.key).transform;
            holder.SetParent(bone, false);
            var ls = bone.lossyScale;
            holder.localScale = new Vector3(1f / Mathf.Max(Mathf.Abs(ls.x), 1e-5f), 1f / Mathf.Max(Mathf.Abs(ls.y), 1e-5f), 1f / Mathf.Max(Mathf.Abs(ls.z), 1e-5f));
            holder.localRotation = Quaternion.Euler(held.Turn);
            var thing = Object.Instantiate(item.prefab, holder, false);
            thing.name = item.key;
            var b = Measure(thing);
            float len = Mathf.Max(b.size.y, 1e-3f);
            float k = held.Length * height / len;
            thing.transform.localScale = thing.transform.localScale * k;
            thing.transform.localPosition = new Vector3(-b.center.x, -(b.min.y + held.Grip * len), -b.center.z) * k;
            heldRenderers = thing.GetComponentsInChildren<Renderer>(true);
        }

        Renderer[] heldRenderers;

        static Transform FindBone(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++)
            {
                var f = FindBone(t.GetChild(i), name);
                if (f != null) return f;
            }
            return null;
        }

        /// <summary>
        /// Poses the figure for this frame: dist is how far it moved since the last frame (game units); attackAge is
        /// seconds since it last struck (its attack plays for a moment), or negative.
        /// </summary>
        public void Animate(float dist, float dt, float attackAge)
        {
            Animate(dist, dt);
            if (!graph.IsValid() || attackLength <= 0f) return;
            float w = 0f;
            if (attackAge >= 0f && attackAge < attackLength)
            {
                float k = attackAge / attackLength;
                w = Mathf.Min(1f, Mathf.Min(k, 1f - k) * 6f);
                attack.SetTime(k * attack.GetAnimationClip().length * 0.999f);
            }
            float rest = 1f - w;
            mixer.SetInputWeight(0, mixer.GetInputWeight(0) * rest);
            mixer.SetInputWeight(1, mixer.GetInputWeight(1) * rest);
            mixer.SetInputWeight(2, w);
            graph.Evaluate(0f);
        }

        /// <summary>Poses the figure for this frame: dist is how far it moved since the last frame (game units).</summary>
        public void Animate(float dist, float dt)
        {
            if (!graph.IsValid()) return;
            dt = Mathf.Max(dt, 1e-4f);
            if (dist > 1.5f) dist = 0f;   // jumped somewhere (a new world)
            const float Tau = Mathf.PI * 2f;
            phase = (phase + dist / (1.5f * height) * Tau) % Tau;
            bool moving = dist / dt > 0.15f;
            amp += ((moving ? 1f : 0f) - amp) * Mathf.Min(1f, dt * (moving ? 10f : 6f));
            // Coming to a stop, finish the step towards standing rather than freezing mid-stride.
            if (!moving && amp > 0.01f) phase += (Mathf.Round(phase / Mathf.PI) * Mathf.PI - phase) * Mathf.Min(1f, dt * 8f);

            idleTime = (idleTime + dt) % idleLength;
            idle.SetTime(idleTime);
            walk.SetTime(((phase / Tau) % 1f + 1f) % 1f * walkLength);
            float blend = Mathf.Clamp01(amp);
            mixer.SetInputWeight(0, 1f - blend);
            mixer.SetInputWeight(1, blend);
            graph.Evaluate(0f);
        }

        MaterialPropertyBlock flashBlock;
        (Renderer r, int i, string prop, Color c)[] flashColours;
        float flashNow;

        /// <summary>Tints the figure red by k (0 to 1), for a moment after it's hit.</summary>
        public void Flash(float k)
        {
            k = Mathf.Clamp01(k);
            if (k <= 0f && flashNow <= 0f) return;
            flashNow = k;
            if (flashColours == null)
            {
                var list = new System.Collections.Generic.List<(Renderer, int, string, Color)>();
                foreach (var r in renderers)
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i];
                        if (m == null) continue;
                        string prop = m.HasProperty("baseColorFactor") ? "baseColorFactor" : m.HasProperty("_BaseColor") ? "_BaseColor" : null;
                        if (prop != null) list.Add((r, i, prop, m.GetColor(prop)));
                    }
                }
                flashColours = list.ToArray();
                flashBlock = new MaterialPropertyBlock();
            }
            foreach (var (r, i, prop, c) in flashColours)
            {
                flashBlock.Clear();
                if (k > 0f) flashBlock.SetColor(prop, Color.Lerp(c, new Color(1f, 0.12f, 0.08f, c.a), k * 0.75f));
                r.SetPropertyBlock(flashBlock, i);
            }
        }

        public void SetVisible(bool on)
        {
            if (on == visible) return;
            visible = on;
            foreach (var r in renderers) r.enabled = on;
            if (heldRenderers != null) foreach (var r in heldRenderers) r.enabled = on;
        }

        public void Destroy()
        {
            if (graph.IsValid()) graph.Destroy();
            if (Application.isPlaying) Object.Destroy(Root); else Object.DestroyImmediate(Root);
        }

        /// <summary>
        /// The clip whose name best matches the first word that matches anything (as the raylib FindAnim): a name that is
        /// the word, or ends in "|word" (Blender's "Armature|Walk"), before one that merely contains it.
        /// </summary>
        static AnimationClip FindClip(AnimationClip[] clips, params string[] words)
        {
            if (clips == null) return null;
            foreach (var w in words)
            {
                foreach (var c in clips)
                    if (c != null && (c.name.Equals(w, System.StringComparison.OrdinalIgnoreCase) || c.name.EndsWith("|" + w, System.StringComparison.OrdinalIgnoreCase)))
                        return c;
                foreach (var c in clips)
                    if (c != null && c.name.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0) return c;
            }
            return null;
        }

        /// <summary>Named materials take new colours (case doesn't matter, as in raylib); a tint multiplies every colour.</summary>
        static void Recolour(GameObject inst, (string mat, Color32 col)[] wear, Color32? tint)
        {
            if ((wear == null || wear.Length == 0) && tint == null) return;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null) continue;
                    string name = mats[i].name;
                    Color? col = null;
                    if (wear != null)
                        foreach (var (mat, c) in wear)
                            if (string.Equals(name, mat, System.StringComparison.OrdinalIgnoreCase)) col = (Color)c;
                    if (col == null && tint == null) continue;
                    var m = mats[i] = new Material(mats[i]) { name = name };   // a copy, so the imported model is untouched
                    string prop = m.HasProperty("baseColorFactor") ? "baseColorFactor" : m.HasProperty("_BaseColor") ? "_BaseColor" : null;
                    if (prop == null) continue;
                    var baseCol = col ?? m.GetColor(prop);
                    if (tint is Color32 t) baseCol *= (Color)t;
                    baseCol.a = 1f;
                    m.SetColor(prop, baseCol);
                }
                r.sharedMaterials = mats;
            }
        }

        /// <summary>Bounds of the model as posed, relative to its parent.</summary>
        static Bounds Measure(GameObject inst)
        {
            var parent = inst.transform.parent;
            var toParent = parent != null ? parent.worldToLocalMatrix : Matrix4x4.identity;
            bool any = false;
            var b = new Bounds();
            void Add(Vector3 world)
            {
                var p = toParent.MultiplyPoint3x4(world);
                if (!any) { b = new Bounds(p, Vector3.zero); any = true; } else b.Encapsulate(p);
            }
            // Skinned meshes are placed by their bones alone (in glTF the mesh node's own transform doesn't count), so
            // skin each vertex the way the GPU does: the weighted sum of bone-to-world times bind pose.
            foreach (var sk in inst.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var mesh = sk.sharedMesh;
                if (mesh == null) continue;
                var bones = sk.bones;
                var bind = mesh.bindposes;
                var weights = mesh.boneWeights;
                var verts = mesh.vertices;
                if (bones == null || bones.Length == 0 || weights.Length != verts.Length)
                {
                    foreach (var v in verts) Add(sk.transform.TransformPoint(v));
                    continue;
                }
                var skin = new Matrix4x4[bones.Length];
                for (int i = 0; i < bones.Length; i++)
                    skin[i] = bones[i] != null && i < bind.Length ? bones[i].localToWorldMatrix * bind[i] : sk.transform.localToWorldMatrix;
                for (int i = 0; i < verts.Length; i++)
                {
                    var w = weights[i];
                    var v = verts[i];
                    var p = skin[w.boneIndex0].MultiplyPoint3x4(v) * w.weight0 + skin[w.boneIndex1].MultiplyPoint3x4(v) * w.weight1
                          + skin[w.boneIndex2].MultiplyPoint3x4(v) * w.weight2 + skin[w.boneIndex3].MultiplyPoint3x4(v) * w.weight3;
                    float sum = w.weight0 + w.weight1 + w.weight2 + w.weight3;
                    Add(sum > 1e-4f ? p / sum : sk.transform.TransformPoint(v));
                }
            }
            foreach (var mf in inst.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null) continue;
                foreach (var v in mf.sharedMesh.vertices) Add(mf.transform.TransformPoint(v));
            }
            return any ? b : new Bounds(Vector3.up * 0.5f, Vector3.one);
        }
    }
}
