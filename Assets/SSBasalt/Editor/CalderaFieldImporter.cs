// Unity 6.3 / URP. Only the imported prefab, meshes and material enter builds.
// No active-scene access, runtime scripts, external importer or package dependency.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace PlanetSurvival.Caldera.EditorTools
{
    [ScriptedImporter(1, "calderafield")]
    public sealed class CalderaFieldImporter : ScriptedImporter
    {
        const string DefaultFile = "Assets/SSBasalt/BasaltField.calderafield";

        // Source format BAS1: little endian, Unity coordinates in metres.
        // The file is deliberately small; reject invalid sizes before allocating buffers.
        static Vector3 ReadPoint(BinaryReader r)
        {
            var p = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (!(p.sqrMagnitude < 512 * 512))
                throw new InvalidDataException("Non-finite or out-of-range Caldera position.");
            return p;
        }

        struct Chunk
        {
            public string Name;
            public Vector3 Pivot;
            public Vector3[] Positions;
            public Color32[] Colors;
            public int[] Indices;
        }

        static Chunk[] ReadFile(string path)
        {
            using var stream = File.OpenRead(path);
            using var r = new BinaryReader(stream, Encoding.ASCII);
            if (stream.Length > 16 * 1024 * 1024 || r.ReadUInt32() != 0x31534142)
                throw new InvalidDataException("Expected a BAS1 geometry file.");
            int count = r.ReadInt32();
            if (count < 1 || count > 128) throw new InvalidDataException("Invalid Caldera chunk count.");
            var chunks = new Chunk[count];
            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                int len = r.ReadByte();
                if (len < 1 || len > 80) throw new InvalidDataException("Invalid mesh name size.");
                string name = Encoding.ASCII.GetString(r.ReadBytes(len));
                if (!names.Add(name) || name.Length != len ||
                    !System.Text.RegularExpressions.Regex.IsMatch(name, @"^[a-zA-Z0-9_]+$"))
                    throw new InvalidDataException("Invalid Caldera mesh name.");
                var pivot = ReadPoint(r);
                int n = r.ReadInt32(), m = r.ReadInt32();
                if (n < 3 || n > 65535 || m < 3 || m > 1200000 || m % 3 != 0 ||
                    n * 16L + m * 2L > stream.Length - stream.Position)
                    throw new InvalidDataException("Invalid or truncated Caldera mesh.");
                var positions = new Vector3[n];
                var colors = new Color32[n];
                var indices = new int[m];
                for (int j = 0; j < n; j++)
                {
                    positions[j] = ReadPoint(r);
                    colors[j] = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), r.ReadByte());
                }
                for (int j = 0; j < m; j++)
                {
                    int index = r.ReadUInt16();
                    if (index >= n) throw new InvalidDataException("Caldera vertex index out of range.");
                    indices[j] = index;
                }
                chunks[i] = new Chunk { Name = name, Pivot = pivot, Positions = positions,
                    Colors = colors, Indices = indices };
            }
            if (stream.Position != stream.Length) throw new InvalidDataException("Trailing bytes in BAS1.");
            return chunks;
        }

        public override void OnImportAsset(AssetImportContext ctx)
        {
            string folder = Path.GetDirectoryName(ctx.assetPath) ?? "Assets";
            string shaderPath = folder.Replace('\\', '/') + "/CalderaVertex.shader";
            ctx.DependsOnArtifact(shaderPath);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(shaderPath);
            if (shader == null)
            {
                ctx.LogImportError("Place CalderaVertex.shader beside the .calderafield file and reimport.");
                return;
            }
            var chunks = ReadFile(ctx.assetPath);
            var material = new Material(shader) { name = "Caldera • Painted Dusk" };
            ctx.AddObjectToAsset("DuskVertexRGB", material);
            var root = new GameObject("BasaltField");
            ctx.AddObjectToAsset("Field", root);
            ctx.SetMainObject(root);
            foreach (var chunk in chunks)
            {
                var mesh = new Mesh { name = chunk.Name, indexFormat = IndexFormat.UInt16 };
                mesh.vertices = chunk.Positions;
                mesh.colors32 = chunk.Colors;
                mesh.triangles = chunk.Indices;
                mesh.RecalculateBounds();
                ctx.AddObjectToAsset("Mesh_" + chunk.Name, mesh);
                var child = new GameObject(chunk.Name);
                child.transform.SetParent(root.transform, false);
                child.transform.localPosition = chunk.Pivot;
                child.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = child.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                renderer.lightProbeUsage = LightProbeUsage.Off;
                renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
            }
        }

        [MenuItem("PlanetSurvival/Caldera/Select and Validate Field")]
        public static void ValidateField()
        {
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(DefaultFile);
            if (model == null) throw new InvalidDataException("Caldera import missing. Check " + DefaultFile);
            var filters = model.GetComponentsInChildren<MeshFilter>(true);
            if (filters.Length != 14 || model.GetComponentsInChildren<Collider>(true).Length != 0)
                throw new InvalidDataException("Expected 14 visual meshes and no colliders.");
            int vertices = 0, triangles = 0;
            Material shared = null;
            foreach (var filter in filters)
            {
                var mesh = filter.sharedMesh;
                var renderer = filter.GetComponent<MeshRenderer>();
                if (mesh == null || mesh.subMeshCount != 1 || !mesh.HasVertexAttribute(VertexAttribute.Color)
                    || renderer == null || renderer.sharedMaterial == null || renderer.sharedMaterial.shader == null
                    || ShaderUtil.ShaderHasError(renderer.sharedMaterial.shader))
                    throw new InvalidDataException("Missing field data or shader error in: " + filter.name);
                if (shared == null) shared = renderer.sharedMaterial;
                else if (renderer.sharedMaterial != shared)
                    throw new InvalidDataException("Expected one shared Caldera material.");
                vertices += mesh.vertexCount;
                triangles += (int)(mesh.GetIndexCount(0) / 3);
            }
            if (vertices != 37102 || triangles != 23716)
                throw new InvalidDataException("Caldera v1 geometry totals differ. Check your source version.");
            Selection.activeObject = model;
            EditorGUIUtility.PingObject(model);
            Debug.Log($"Caldera import: {filters.Length} meshes, {vertices} vertices, {triangles} triangles, 1 material, 0 colliders.", model);
        }
    }
}
