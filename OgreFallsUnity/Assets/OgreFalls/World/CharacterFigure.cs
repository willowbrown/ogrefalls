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
        AnimationClipPlayable idle, walk;
        readonly float idleLength, walkLength;
        float phase, amp, idleTime;
        bool visible = true;

        public CharacterFigure(CharacterModel model, float height, (string mat, Color32 col)[] wear)
        {
            this.height = height;
            Root = new GameObject(model.key);
            var inst = Object.Instantiate(model.prefab, Root.transform, false);
            inst.name = "Model";
            Recolour(inst, wear);

            var animator = inst.GetComponentInChildren<Animator>(true);
            if (animator == null) animator = inst.AddComponent<Animator>();
            animator.runtimeAnimatorController = null;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var idleClip = FindClip(model.clips, "Idle", "Walk");
            var walkClip = FindClip(model.clips, "Walk", "Run");
            if (idleClip != null) idleClip.SampleAnimation(animator.gameObject, 0f);

            // Stand it the right height with its feet on the ground, measured in its idle pose.
            var b = Measure(inst);
            float s = b.size.y > 1e-4f ? height / b.size.y : 1f;
            inst.transform.localScale *= s;
            inst.transform.localPosition = new Vector3(-b.center.x * s, -b.min.y * s, -b.center.z * s);
            renderers = inst.GetComponentsInChildren<Renderer>(true);
            foreach (var r in renderers)
                if (r is SkinnedMeshRenderer sk) sk.updateWhenOffscreen = true;

            if (idleClip == null && walkClip == null) return;
            graph = PlayableGraph.Create("Figure " + model.key);
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
            mixer = AnimationMixerPlayable.Create(graph, 2);
            output.SetSourcePlayable(mixer);
            idle = AnimationClipPlayable.Create(graph, idleClip != null ? idleClip : walkClip);
            walk = AnimationClipPlayable.Create(graph, walkClip != null ? walkClip : idleClip);
            idleLength = Mathf.Max(idle.GetAnimationClip().length, 1e-3f);
            walkLength = Mathf.Max(walk.GetAnimationClip().length, 1e-3f);
            graph.Connect(idle, 0, mixer, 0);
            graph.Connect(walk, 0, mixer, 1);
            mixer.SetInputWeight(0, 1f);
            mixer.SetInputWeight(1, 0f);
            graph.Play();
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

        public void SetVisible(bool on)
        {
            if (on == visible) return;
            visible = on;
            foreach (var r in renderers) r.enabled = on;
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

        static void Recolour(GameObject inst, (string mat, Color32 col)[] wear)
        {
            if (wear == null || wear.Length == 0) return;
            foreach (var r in inst.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                    foreach (var (mat, col) in wear)
                        if (mats[i] != null && mats[i].name == mat)
                        {
                            var m = mats[i] = new Material(mats[i]) { name = mat };   // a copy, so the imported model is untouched
                            if (m.HasProperty("baseColorFactor")) m.SetColor("baseColorFactor", col);
                            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", col);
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
