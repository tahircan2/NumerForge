using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

// Derives the existing licensed mask shader without editing vendor files or changing the rig.
public static class UnitSurfaceArtBuilder
{
    private const string ShaderSource = "Assets/Polytope Studio/Lowpoly_Characters/Sources/Modular_Armors/Shaders/PT_Armors_Shader_PBR.shader";
    private const string ShaderPath = "Assets/Art/Shaders/UnitFabric.shader";
    private const string MaterialPath = "Assets/Art/Materials/M_PT_Armors.mat";

    [MenuItem("Tools/CSE377/Art/Polish Unit Surfaces")]
    public static void Build()
    {
        var shader = File.ReadAllText(ShaderSource).Replace("\r\n","\n").Split(new[] { "/*ASEBEGIN" },StringSplitOptions.None)[0];
        if (!shader.Contains("o.Albedo = lerpResult64.rgb;") || !shader.Contains("float2 uv2_texcoord2;"))
            throw new InvalidOperationException("Polytope mask shader changed; review the fabric integration.");
        shader = shader.Replace("Polytope Studio/ PT_Medieval Armors Shader PBR","NumerForge/Layered Unit Fabric")
            .Replace("Properties\n\t{","Properties\n\t{\n        _FabricTrim(\"Fabric trim\",Color) = (.58,.43,.22,1)\n        _FabricOrnament(\"Scholarly ornament\",Range(0,1)) = 0")
            .Replace("#pragma surface surf Standard keepalpha","#pragma surface surf Standard vertex:FabricVertex keepalpha")
            .Replace("float2 uv2_texcoord2;","float2 uv2_texcoord2;\n            float3 fabricRest;")
            .Replace("void surf( Input i , inout SurfaceOutputStandard o )",@"
        uniform float4 _FabricTrim;
        uniform float _FabricOrnament;
        void FabricVertex(inout appdata_full v,out Input o)
        {
            UNITY_INITIALIZE_OUTPUT(Input,o);
            o.fabricRest = v.texcoord2.xyz;
        }
        void surf( Input i , inout SurfaceOutputStandard o )")
            .Replace("o.Albedo = lerpResult64.rgb;",@"
            float3 p = i.fabricRest;
            float cloth = saturate(3-dot(tex2DNode170.rgb,float3(1,1,1)));
            float leather = saturate(3-dot(tex2DNode159.rgb,float3(1,1,1)));
            float fine = 1-saturate(max(length(ddx(p)),length(ddy(p)))*85);
            float weave = sin(p.x*320)*sin(p.y*340)*.035*fine;
            float folds = sin(p.x*29+p.y*5)*.035+cos(p.y*27)*.025;
            float hem = 1-smoothstep(.008,.018,abs(p.y-.84));
            float neckline = (1-smoothstep(.006,.013,abs(p.y-1.38)))*(1-smoothstep(.11,.16,abs(p.x)));
            float seam = (1-smoothstep(.002,.006,abs(p.x)))*step(.87,p.y)*step(p.y,1.35);
            float stitch = (1-smoothstep(.003,.006,abs(abs(p.y-.84)-.025)))*(.4+.6*step(0,sin(p.x*190)));
            float stole = (1-smoothstep(.012,.020,abs(abs(p.x)-.13)))*step(.87,p.y)*step(p.y,1.36)*_FabricOrnament;
            float2 crest = p.xy-float2(0,1.18);
            float seal = (1-smoothstep(.004,.010,abs(length(crest)-.065)))*_FabricOrnament;
            float rune = (1-smoothstep(.004,.009,abs(crest.x)))*step(abs(crest.y),.05)*_FabricOrnament;
            float trim = saturate(max(max(hem,neckline),max(stitch,max(stole,max(seal,rune)))));
            float3 fabric = lerpResult64.rgb*(1+weave+folds-.12*seam);
            o.Albedo = lerp(lerpResult64.rgb,fabric,cloth+leather*.3);
            float artisan = 1-step(.1,_FabricOrnament);
            float front = smoothstep(.025,.05,p.z);
            float boundary = min(.205-abs(p.x),min(p.y-.82,1.27-p.y));
            float apron = smoothstep(0,.008,boundary);
            float straps = (1-smoothstep(.012,.020,abs(abs(p.x)-.16)))*step(1.26,p.y)*step(p.y,1.41);
            float edgeThread = 1-smoothstep(.003,.007,abs(boundary-.017));
            float pocket = (1-smoothstep(.003,.007,abs(p.y-1.05)))*step(abs(p.x),.12);
            float3 hide = float3(.24,.13,.065)*(1+folds*2+weave);
            hide = lerp(hide,float3(.63,.43,.22),max(edgeThread,pocket)*.65);
            o.Albedo = lerp(o.Albedo,hide,cloth*artisan*front*max(apron,straps));
            o.Albedo = lerp(o.Albedo,_FabricTrim.rgb*tex2DNode199.rgb,cloth*trim*.9);");
        File.WriteAllText(ShaderPath,"// Project fabric extension of the licensed Polytope armor shader. Vendor source is unchanged.\n"+shader);
        AssetDatabase.ImportAsset(ShaderPath,ImportAssetOptions.ForceUpdate);
        var fabricShader = AssetDatabase.LoadAssetAtPath<Shader>(ShaderPath);
        if (fabricShader == null || ShaderUtil.ShaderHasError(fabricShader)) throw new InvalidOperationException("Unit fabric shader did not compile.");
        var armor = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        armor.shader = fabricShader; armor.SetColor("_FabricTrim",new Color(.56f,.43f,.24f)); armor.SetFloat("_FabricOrnament",.2f);
        EditorUtility.SetDirty(armor); AssetDatabase.SaveAssetIfDirty(armor);
        foreach(string unit in new[] { "Worker","Spearman","Archer","Cavalry","NumericAdept" })
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>($"Assets/Art/Resources/Units/PF_UNIT_{unit}_Body.asset");
            // Rest-position coordinates keep stitching attached while the same bones animate the body.
            mesh.SetUVs(2,new List<Vector3>(mesh.vertices)); EditorUtility.SetDirty(mesh); AssetDatabase.SaveAssetIfDirty(mesh);
            if(unit is not ("Worker" or "NumericAdept")) continue;
            string path=$"Assets/Art/Materials/M_PT_{unit}_Fabric.mat";
            var material=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(material == null) { material=new Material(armor); AssetDatabase.CreateAsset(material,path); }
            else EditorUtility.CopySerialized(armor,material);
            material.name="M_PT_"+unit+"_Fabric";
            bool scholar=unit=="NumericAdept";
            material.SetColor("_CLOTH3COLOR",scholar?new Color(.36f,.32f,.27f):new Color(.90f,.80f,.62f));
            material.SetColor("_FabricTrim",scholar?new Color(.78f,.58f,.24f):new Color(.30f,.22f,.13f));
            material.SetFloat("_FabricOrnament",scholar?1f:0f);
            EditorUtility.SetDirty(material); AssetDatabase.SaveAssetIfDirty(material);
            string prefabPath=$"Assets/Art/Resources/Units/PF_UNIT_{unit}.prefab";
            var root=PrefabUtility.LoadPrefabContents(prefabPath);
            try
            {
                var body=root.GetComponentsInChildren<SkinnedMeshRenderer>().Single(x=>x.name=="CombinedBody");
                var materials=body.sharedMaterials;materials[0]=material;body.sharedMaterials=materials;
                PrefabUtility.SaveAsPrefabAsset(root,prefabPath);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
    }
}
