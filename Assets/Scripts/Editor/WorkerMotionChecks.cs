using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

public static class WorkerMotionChecks
{
    [MenuItem("NumerForge/Checks/Worker harvest and pick")]
    public static string Run()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Run worker motion checks in Edit Mode.");
        void Check(bool ok, string message) { if (!ok) throw new InvalidOperationException(message); }
        var mesh = Resources.Load<Mesh>("Props/Tool_Pickaxe");
        Check(mesh != null && mesh.bounds.size.x > mesh.bounds.size.z * 5,
            "Pick head lies in the swing plane, rather than across it.");
        var source = AssetDatabase.LoadAllAssetsAtPath("Assets/Art/Source/Mixamo/MX_Worker_PullPlant.fbx")
            .OfType<AnimationClip>().First(c => !c.name.StartsWith("__"));
        var baked = AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/Baked/ST_Worker_Gather.anim");
        Check(Mathf.Abs(source.length - baked.length) < .01f && AnimationUtility.GetAnimationClipSettings(baked).loopTime,
            "Harvest preserves the downloaded cadence and loops.");
        Check(baked.events.Count(e => e.functionName == "Contact") == 1, "Harvest retains one real hand-contact marker.");
        using (var rig = new UnitStance.Rig())
        {
            var expected = new HumanPose(); var actual = new HumanPose();
            float minHip = float.MaxValue, maxHip = float.MinValue;
            for (int i = 0; i <= 120; i++)
            {
                float t = source.length * i / 120f;
                source.SampleAnimation(rig.go, t); rig.handler.GetHumanPose(ref expected);
                baked.SampleAnimation(rig.go, t); rig.handler.GetHumanPose(ref actual);
                Check(Vector3.Distance(expected.bodyPosition, actual.bodyPosition) < .005f, "Harvest keeps source pelvis motion.");
                for (int m = 0; m < actual.muscles.Length; m++)
                    Check(!float.IsNaN(actual.muscles[m]) && Mathf.Abs(expected.muscles[m] - actual.muscles[m]) < .04f,
                        "Harvest preserves the full-body pose without forced tool-arm IK.");
                float h = rig.Bone(HumanBodyBones.Hips).position.y;
                minHip = Mathf.Min(minHip, h); maxHip = Mathf.Max(maxHip, h);
            }
            Check(maxHip - minHip > .05f, "The body moves with the harvest rather than freezing in a hand-only pose.");
        }
        var worker = (GameObject)PrefabUtility.InstantiatePrefab(Resources.Load<GameObject>("Units/PF_UNIT_Worker"));
        try
        {
            var animator = worker.GetComponentsInChildren<Animator>().First(a => a.name == "Model");
            Check(!animator.applyRootMotion, "World movement stays authoritative.");
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate; // The offscreen Editor fixture must still update bones.
            animator.fireEvents = false;
            animator.Rebind(); animator.Update(0);
            var mine=AssetDatabase.LoadAssetAtPath<AnimationClip>("Assets/Art/Animation/Baked/ST_Worker_Mine.anim");
            float contact=mine.events.First(e=>e.functionName=="Contact").time/mine.length;
            animator.Play("Mine", 0, contact); animator.Update(.0001f);
            var tool = worker.GetComponentsInChildren<Transform>(true).First(t => t.name == "PT_ShortWaraxe_01_a");
            Check(Mathf.Abs(tool.TransformDirection(Vector3.right).y) > .5f,
                "The pick's head turns toward the ground during the downstroke.");
            animator.Rebind(); animator.Update(0);
            animator.SetBool("IsGathering", true); animator.SetInteger("WorkKind", 2);
            for (int i = 0; i < 720; i++) animator.Update(1f / 60);
            Check(animator.GetCurrentAnimatorClipInfo(0).Any(c => c.clip == baked)
                && animator.GetCurrentAnimatorStateInfo(0).normalizedTime > 2, "The existing worker controller plays the new harvest across loops.");
            Check(animator.transform.localPosition.sqrMagnitude < .0001f, "Harvest does not move the model root.");
            animator.SetBool("IsGathering", false); animator.SetFloat("Speed", 3f);
            for (int i = 0; i < 60; i++) animator.Update(1f / 60);
            Check(!animator.GetCurrentAnimatorClipInfo(0).Any(c => c.clip == baked), "Moving away exits the harvest normally.");
        }
        finally { UnityEngine.Object.DestroyImmediate(worker); }
        return "Worker harvest full-body/cadence/contact and pick-plane checks passed";
    }
}
