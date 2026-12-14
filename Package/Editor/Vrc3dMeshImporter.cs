using System;
using System.IO;
using System.Text;
using UnityEditor.AssetImporters;
using UnityEngine;
using UnityEngine.Rendering;

namespace VccMcp.Editor
{
    [ScriptedImporter(1, "vrcmesh")]
    public sealed class Vrc3dMeshImporter : ScriptedImporter
    {
        public override void OnImportAsset(AssetImportContext context)
        {
            using var reader = new BinaryReader(File.OpenRead(context.assetPath));
            string signature = Encoding.ASCII.GetString(reader.ReadBytes(8));
            if (signature != "VRC3D001" && signature != "OLH3D001")
                throw new InvalidDataException("Invalid VRC-3d mesh header.");

            int vertexCount = ReadCount(reader, 2_000_000);
            int submeshCount = ReadCount(reader, 256);
            var positions = new Vector3[vertexCount];
            var normals = new Vector3[vertexCount];
            var uv = new Vector2[vertexCount];
            for (int i = 0; i < vertexCount; i++)
            {
                positions[i] = ReadVector(reader);
                normals[i] = ReadVector(reader);
                uv[i] = new Vector2(ReadFloat(reader), ReadFloat(reader));
            }

            var materials = new Material[submeshCount];
            var surfaces = new int[submeshCount][];
            var names = new string[submeshCount];
            var colors = new Color32[submeshCount];
            var emissions = new float[submeshCount];
            for (int slot = 0; slot < submeshCount; slot++)
            {
                names[slot] = Encoding.UTF8.GetString(reader.ReadBytes(ReadCount(reader, 256)));
                colors[slot] = new Color32(reader.ReadByte(), reader.ReadByte(), reader.ReadByte(), 255);
                emissions[slot] = ReadFloat(reader);
                int count = ReadCount(reader, 6_000_000);
                if (count % 3 != 0 || count * 4L > reader.BaseStream.Length - reader.BaseStream.Position)
                    throw new InvalidDataException("Invalid VRC-3d triangle count.");
                var triangles = new int[count];
                for (int i = 0; i < count; i++)
                {
                    uint index = reader.ReadUInt32();
                    if (index >= vertexCount)
                        throw new InvalidDataException("VRC-3d triangle references a missing vertex.");
                    triangles[i] = (int)index;
                }
                surfaces[slot] = triangles;
            }
            if (reader.BaseStream.Position != reader.BaseStream.Length)
                throw new InvalidDataException("Unexpected data at the end of a VRC-3d mesh.");

            string name = Path.GetFileNameWithoutExtension(context.assetPath);
            var mesh = new Mesh
            {
                name = name,
                indexFormat = vertexCount > 65_535 ? IndexFormat.UInt32 : IndexFormat.UInt16,
                vertices = positions,
                normals = normals,
                uv = uv,
                subMeshCount = submeshCount
            };
            var shader = Shader.Find("Standard");
            for (int slot = 0; slot < submeshCount; slot++)
            {
                mesh.SetTriangles(surfaces[slot], slot, false);
                var material = new Material(shader) { name = names[slot], color = colors[slot] };
                material.SetFloat("_Glossiness", 0.14f);
                if (emissions[slot] > 0)
                {
                    material.EnableKeyword("_EMISSION");
                    material.SetColor("_EmissionColor", (Color)colors[slot] * emissions[slot]);
                }
                materials[slot] = material;
                context.AddObjectToAsset("material-" + slot, material);
            }
            mesh.RecalculateBounds();
            mesh.RecalculateTangents();

            var model = new GameObject(name);
            model.AddComponent<MeshFilter>().sharedMesh = mesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = materials;
            context.AddObjectToAsset("mesh", mesh);
            context.AddObjectToAsset("model", model);
            context.SetMainObject(model);
        }

        private static int ReadCount(BinaryReader reader, int limit)
        {
            uint value = reader.ReadUInt32();
            if (value == 0 || value > limit)
                throw new InvalidDataException("Invalid VRC-3d mesh count.");
            return (int)value;
        }

        private static float ReadFloat(BinaryReader reader)
        {
            float value = reader.ReadSingle();
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new InvalidDataException("Invalid VRC-3d coordinate or material value.");
            return value;
        }

        private static Vector3 ReadVector(BinaryReader reader) =>
            new Vector3(ReadFloat(reader), ReadFloat(reader), ReadFloat(reader));
    }
}
