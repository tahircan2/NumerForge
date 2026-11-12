using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Capture the actual controller, rig and tool together, rather than judging muscle curves alone.
public static class WorkerWorkChecks
{
    public static string Run()
    {
        if(EditorApplication.isPlaying)throw new InvalidOperationException("Use Edit Mode.");
        var worker=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Units/PF_UNIT_Worker"));
        try
        {
            var animator=worker.GetComponentsInChildren<Animator>().First(a=>a.name=="Model");
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;animator.applyRootMotion=false;animator.fireEvents=false;
            foreach(var pair in new[]{("Chop","Chopping"),("Mine","Pickaxing")})
            {
                var clip=AssetDatabase.LoadAssetAtPath<AnimationClip>(UnitStance.OutDir+"ST_Worker_"+pair.Item1+".anim");
                if(Mathf.Abs(clip.length-UnitStance.KayKit.Clip(pair.Item2).length)>.01f)
                    throw new Exception("Full-body work retains its authored cadence.");
                float low=float.MaxValue,high=float.MinValue,maxGap=0,maxStep=0;Vector3 previous=default;
                animator.Rebind();animator.Update(0);
                for(int i=0;i<=120;i++)
                {
                    animator.Play(pair.Item1,0,i/120f);animator.Update(.0001f);
                    var hand=animator.GetBoneTransform(HumanBodyBones.RightHand);
                    var hip=animator.GetBoneTransform(HumanBodyBones.Hips).position;
                    low=Mathf.Min(low,hand.position.y);high=Mathf.Max(high,hand.position.y);
                    if(i>0)maxStep=Mathf.Max(maxStep,Vector3.Distance(previous,hip));previous=hip;
                    var left=animator.GetBoneTransform(HumanBodyBones.LeftHand);
                    var tool=worker.GetComponentsInChildren<Transform>(true).First(t=>t.name=="PT_ShortWaraxe_01_a");
                    maxGap=Mathf.Max(maxGap,Vector3.Distance(left.TransformPoint(new Vector3(UnitStance.Palm.x,UnitStance.Palm.y,-UnitStance.Palm.z)),tool.TransformPoint(new Vector3(0,-.04f,0))));
                    if(!float.IsFinite(hip.y) || animator.transform.localPosition.sqrMagnitude>.0001f)throw new Exception("Work has a finite stationary root.");
                }
                if(high-low<.5f || maxStep>.08f || pair.Item1=="Mine" && maxGap>.085f)
                    throw new Exception(pair.Item1+" swing/hip/second-hand limits: "+(high-low)+" / "+maxStep+" / "+maxGap);
            }
            return "PASS authored work cadence, 242 full-body poses, swing reach, hip continuity, off-hand contact and stationary model root";
        }
        finally {UnityEngine.Object.DestroyImmediate(worker);}
    }

    public static string Capture(string path)
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Use Edit Mode.");
        var preview=new PreviewRenderUtility();
        var sheet=new Texture2D(8*200,2*280,TextureFormat.RGB24,false);
        var worker=UnityEngine.Object.Instantiate(Resources.Load<GameObject>("Units/PF_UNIT_Worker"));
        preview.AddSingleGO(worker);
        try
        {
            foreach(var script in worker.GetComponentsInChildren<MonoBehaviour>())script.enabled=false;
            var animator=worker.GetComponentsInChildren<Animator>().First(a=>a.name=="Model");
            animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;animator.applyRootMotion=false;animator.fireEvents=false;
            var tool=worker.GetComponentsInChildren<Transform>(true).First(t=>t.name=="PT_ShortWaraxe_01_a");
            var axe=tool.GetComponent<MeshFilter>().sharedMesh;
            var skin=worker.GetComponentInChildren<SkinnedMeshRenderer>();
            var posed=new GameObject("PosedMesh",typeof(MeshFilter),typeof(MeshRenderer));posed.transform.SetParent(skin.transform,false);
            posed.GetComponent<MeshRenderer>().sharedMaterials=skin.sharedMaterials;
            var mesh=new Mesh();posed.GetComponent<MeshFilter>().sharedMesh=mesh;skin.enabled=false;
            var camera=preview.camera;camera.orthographic=true;camera.orthographicSize=1.55f;
            camera.transform.rotation=Quaternion.Euler(6,150,0);
            camera.transform.position=new Vector3(0,1.2f,0)-camera.transform.forward*8;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.08f,.11f,.15f);
            preview.ambientColor=new Color(.6f,.6f,.6f);
            preview.lights[0].transform.rotation=Quaternion.Euler(35,180,0);preview.lights[0].intensity=1.4f;
            preview.lights[1].transform.rotation=Quaternion.Euler(15,0,0);preview.lights[1].intensity=1;
            for(int row=0;row<2;row++)for(int frame=0;frame<8;frame++)
            {
                tool.GetComponent<MeshFilter>().sharedMesh=row==0?axe:Resources.Load<Mesh>("Props/Tool_Pickaxe");
                animator.Rebind();animator.Update(0);animator.Play(row==0?"Chop":"Mine",0,frame/8f);animator.Update(.0001f);
                skin.BakeMesh(mesh,true);
                preview.BeginStaticPreview(new Rect(0,0,200,280));preview.Render();var image=preview.EndStaticPreview();
                sheet.SetPixels(frame*200,(1-row)*280,200,280,image.GetPixels());UnityEngine.Object.DestroyImmediate(image);
            }
            UnityEngine.Object.DestroyImmediate(mesh);
            sheet.Apply();Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,sheet.EncodeToPNG());
            return path;
        }
        finally {preview.Cleanup();UnityEngine.Object.DestroyImmediate(sheet);}
    }
}
