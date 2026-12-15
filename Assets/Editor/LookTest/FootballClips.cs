using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PokretArena.EditorTools
{
    /// <summary>
    /// Makes the football animations that the free library lacks: a right-footed kick, a goalkeeper's ready
    /// stance and a dive. They are humanoid clips, so every character in the game can play them.
    /// Muscle directions: leg and arm "Front-Back" grow backwards, "Stretch" grows straighter, "Down-Up" grows upwards.
    /// </summary>
    static class FootballClips
    {
        /// <summary>Seconds into the kick at which the foot meets the ball.</summary>
        public const float KickContact = 0.5f;

        const float FrameRate = 30f;
        const string RightLeg = "Right Upper Leg Front-Back", RightKnee = "Right Lower Leg Stretch", RightFoot = "Right Foot Up-Down";
        const string LeftLeg = "Left Upper Leg Front-Back", LeftKnee = "Left Lower Leg Stretch";
        const string RightOut = "Right Upper Leg In-Out", LeftOut = "Left Upper Leg In-Out";
        const string Spine = "Spine Front-Back", Chest = "Chest Front-Back", Twist = "Chest Twist Left-Right", Head = "Neck Nod Down-Up";
        const string RightArm = "Right Arm Down-Up", RightSwing = "Right Arm Front-Back", RightElbow = "Right Forearm Stretch";
        const string LeftArm = "Left Arm Down-Up", LeftSwing = "Left Arm Front-Back", LeftElbow = "Left Forearm Stretch";

        sealed class Key
        {
            public float time;
            /// <summary>Muscles that differ from the idle stance.</summary>
            public Dictionary<string, float> muscles = new Dictionary<string, float>();
            /// <summary>Only without foot planting: moves and rolls the whole body to its left.</summary>
            public Vector3 move;
            public float roll;
        }

        public static void BuildAll(GameObject model, AnimationClip idle, string folder)
        {
            Build(model, idle, $"{folder}/Kick.anim", false, true, new[]
            {
                new Key { time = 0f },
                new Key { time = 0.18f, muscles = { [RightLeg] = 0.9f, [RightKnee] = 0.5f, [LeftLeg] = 0.25f, [LeftKnee] = 0.7f,
                    [LeftArm] = 0f, [LeftSwing] = 0.2f, [RightArm] = -0.3f, [RightSwing] = 0.5f, [Head] = 0f } },
                new Key { time = 0.36f, muscles = { [RightLeg] = 1.45f, [RightKnee] = -0.55f, [RightOut] = 0.15f, [RightFoot] = 0.7f,
                    [LeftLeg] = 0.45f, [LeftKnee] = 0.62f, [Spine] = -0.15f, [Chest] = -0.2f, [Twist] = 0.45f, [Head] = -0.15f,
                    [LeftArm] = 0.3f, [LeftSwing] = 0.45f, [LeftElbow] = 0.75f, [RightArm] = -0.1f, [RightSwing] = 0.75f, [RightElbow] = 0.6f } },
                new Key { time = KickContact, muscles = { [RightLeg] = 0.3f, [RightKnee] = 0.7f, [RightOut] = 0.1f, [RightFoot] = 0.9f,
                    [LeftLeg] = 0.6f, [LeftKnee] = 0.68f, [Spine] = 0.2f, [Chest] = 0.1f, [Twist] = -0.15f, [Head] = -0.25f,
                    [LeftArm] = 0.2f, [LeftSwing] = -0.15f, [LeftElbow] = 0.7f, [RightArm] = -0.15f, [RightSwing] = 0.8f, [RightElbow] = 0.7f } },
                new Key { time = 0.66f, muscles = { [RightLeg] = -0.62f, [RightKnee] = 0.95f, [RightOut] = -0.05f, [RightFoot] = 0.8f,
                    [LeftLeg] = 0.68f, [LeftKnee] = 0.85f, [Spine] = 0f, [Chest] = 0.1f, [Twist] = -0.5f, [Head] = 0.1f,
                    [LeftArm] = 0.05f, [LeftSwing] = -0.5f, [LeftElbow] = 0.55f, [RightArm] = -0.1f, [RightSwing] = 0.95f, [RightElbow] = 0.75f } },
                new Key { time = 0.95f, muscles = { [RightLeg] = 0f, [RightKnee] = 0.35f, [LeftLeg] = 0.6f, [LeftKnee] = 0.8f,
                    [LeftArm] = -0.2f, [RightArm] = -0.25f, [RightSwing] = 0.5f } },
                new Key { time = 1.35f },
            });

            var ready = new Dictionary<string, float>
            {
                [RightLeg] = 0.02f, [LeftLeg] = 0.02f, [RightKnee] = 0.3f, [LeftKnee] = 0.3f, [RightOut] = 0.35f, [LeftOut] = 0.35f,
                [Spine] = 0.35f, [Chest] = 0.3f, [Head] = 0.35f,
                [RightArm] = -0.2f, [LeftArm] = -0.2f, [RightSwing] = -0.1f, [LeftSwing] = -0.1f, [RightElbow] = 0.35f, [LeftElbow] = 0.35f,
            };
            var low = new Dictionary<string, float>(ready)
            {
                [RightLeg] = -0.06f, [LeftLeg] = -0.06f, [RightKnee] = 0.18f, [LeftKnee] = 0.18f, [RightArm] = -0.12f, [LeftArm] = -0.12f,
            };
            Build(model, idle, $"{folder}/KeeperReady.anim", true, true, new[]
            {
                new Key { time = 0f, muscles = ready },
                new Key { time = 0.4f, muscles = low },
                new Key { time = 0.8f, muscles = ready },
            });

            var flight = new Dictionary<string, float>
            {
                [RightLeg] = 0.5f, [LeftLeg] = 0.1f, [RightKnee] = 0.8f, [LeftKnee] = 0.2f, [RightOut] = 0.4f, [LeftOut] = 0.1f,
                [Spine] = -0.1f, [Chest] = -0.1f, [Head] = 0.3f,
                [RightArm] = 1f, [LeftArm] = 1.05f, [RightSwing] = -0.2f, [LeftSwing] = -0.1f, [RightElbow] = 0.85f, [LeftElbow] = 0.95f,
            };
            Build(model, idle, $"{folder}/KeeperDive.anim", false, false, new[]
            {
                new Key { time = 0f, muscles = ready, move = new Vector3(0f, -0.17f, 0f) },
                new Key { time = 0.16f, muscles = low, move = new Vector3(0.18f, -0.24f, 0f), roll = 14f },
                new Key { time = 0.5f, muscles = flight, move = new Vector3(1.35f, 0.25f, 0f), roll = 68f },
                new Key { time = 0.8f, muscles = flight, move = new Vector3(2.15f, -0.45f, 0f), roll = 88f },
                new Key { time = 0.95f, muscles = flight, move = new Vector3(2.35f, -0.76f, 0f), roll = 90f },
                new Key { time = 1.6f, muscles = flight, move = new Vector3(2.4f, -0.76f, 0f), roll = 90f },
            });
        }

        static void Build(GameObject model, AnimationClip idle, string path, bool loop, bool plantFeet, Key[] keys)
        {
            var instance = Object.Instantiate(model);
            try
            {
                var animator = instance.GetComponent<Animator>();
                idle.SampleAnimation(instance, 0f);
                var handler = new HumanPoseHandler(animator.avatar, instance.transform);
                var pose = new HumanPose();
                handler.GetHumanPose(ref pose);
                var standing = (float[])pose.muscles.Clone();
                Vector3 standingPosition = pose.bodyPosition;
                // Dives start from a stance that faces straight ahead.
                Quaternion standingRotation = plantFeet && !loop ? pose.bodyRotation : Quaternion.Euler(0f, 180f, 0f);
                float scale = animator.humanScale;

                Transform left = animator.GetBoneTransform(HumanBodyBones.LeftFoot), right = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                Vector3 plant = left.position;
                float floor = Mathf.Min(left.position.y, right.position.y);

                var muscleCurves = HumanTrait.MuscleName.Select((name, i) =>
                    Smooth(keys, key => key.muscles.TryGetValue(name, out float value) ? value : standing[i])).ToArray();
                var moveX = Smooth(keys, key => key.move.x);
                var moveY = Smooth(keys, key => key.move.y);
                var roll = Smooth(keys, key => key.roll);

                var output = Enumerable.Range(0, HumanTrait.MuscleCount).Select(_ => new AnimationCurve()).ToArray();
                var position = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };
                var rotation = new[] { new AnimationCurve(), new AnimationCurve(), new AnimationCurve(), new AnimationCurve() };

                int frames = Mathf.RoundToInt(keys[^1].time * FrameRate);
                for (int frame = 0; frame <= frames; frame++)
                {
                    float time = frame / FrameRate;
                    for (int i = 0; i < output.Length; i++) pose.muscles[i] = muscleCurves[i].Evaluate(time);

                    // The models face -z, so their left is +x and rolling to the left is negative around z.
                    pose.bodyPosition = standingPosition + new Vector3(moveX.Evaluate(time), moveY.Evaluate(time), 0f) / scale;
                    pose.bodyRotation = Quaternion.Euler(0f, 0f, -roll.Evaluate(time)) * standingRotation;
                    handler.SetHumanPose(ref pose);
                    if (plantFeet)
                    {
                        Vector3 slip = loop
                            ? new Vector3(0f, Mathf.Min(left.position.y, right.position.y) - floor, 0f)
                            : left.position - plant;
                        pose.bodyPosition -= slip / scale;
                    }

                    for (int i = 0; i < output.Length; i++) output[i].AddKey(time, pose.muscles[i]);
                    for (int i = 0; i < 3; i++) position[i].AddKey(time, pose.bodyPosition[i]);
                    for (int i = 0; i < 4; i++) rotation[i].AddKey(time, pose.bodyRotation[i]);
                }

                var clip = new AnimationClip { frameRate = FrameRate };
                for (int i = 0; i < output.Length; i++) Set(clip, CurveName(HumanTrait.MuscleName[i]), output[i]);
                for (int i = 0; i < 3; i++) Set(clip, "RootT." + "xyz"[i], position[i]);
                for (int i = 0; i < 4; i++) Set(clip, "RootQ." + "xyzw"[i], rotation[i]);

                var settings = AnimationUtility.GetAnimationClipSettings(clip);
                settings.loopTime = loop;
                settings.loopBlendOrientation = settings.loopBlendPositionY = settings.loopBlendPositionXZ = true;
                settings.keepOriginalOrientation = settings.keepOriginalPositionY = settings.keepOriginalPositionXZ = true;
                AnimationUtility.SetAnimationClipSettings(clip, settings);

                AssetDatabase.DeleteAsset(path);
                AssetDatabase.CreateAsset(clip, path);
            }
            finally
            {
                Object.DestroyImmediate(instance);
            }
        }

        static AnimationCurve Smooth(Key[] keys, System.Func<Key, float> value)
        {
            var curve = new AnimationCurve(keys.Select(key => new Keyframe(key.time, value(key))).ToArray());
            for (int i = 0; i < curve.length; i++)
            {
                AnimationUtility.SetKeyLeftTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
                AnimationUtility.SetKeyRightTangentMode(curve, i, AnimationUtility.TangentMode.ClampedAuto);
            }
            return curve;
        }

        static void Set(AnimationClip clip, string property, AnimationCurve curve) =>
            AnimationUtility.SetEditorCurve(clip, EditorCurveBinding.FloatCurve("", typeof(Animator), property), curve);

        /// <summary>Clips name finger muscles differently from HumanTrait: "LeftHand.Thumb.1 Stretched".</summary>
        static string CurveName(string muscle)
        {
            foreach (string side in new[] { "Left", "Right" })
                foreach (string finger in new[] { "Thumb", "Index", "Middle", "Ring", "Little" })
                    if (muscle.StartsWith($"{side} {finger} ")) return $"{side}Hand.{finger}.{muscle.Substring(side.Length + finger.Length + 2)}";
            return muscle;
        }
    }
}
