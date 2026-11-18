using System.Collections.Generic;
using UnityEngine;

namespace FinalProject.DebugTools
{
    /// <summary>
    /// Builds simple colored debug meshes out of thin square bars. Bars are real 3D geometry, so they
    /// stay the same physical thickness in each eye (screen-space lines look flat and shimmer in VR).
    /// Pair with the "FinalProject/Debug/Unlit Vertex Color" shader.
    /// </summary>
    public sealed class DebugMeshBuilder
    {
        readonly List<Vector3> m_Vertices = new List<Vector3>();
        readonly List<Color32> m_Colors = new List<Color32>();
        readonly List<int> m_Indices = new List<int>();

        public void Clear()
        {
            m_Vertices.Clear();
            m_Colors.Clear();
            m_Indices.Clear();
        }

        /// <summary>A square bar from a to b, <paramref name="thickness"/> wide.</summary>
        public void AddBar(Vector3 a, Vector3 b, float thickness, Color color)
        {
            var axis = b - a;
            if (axis.sqrMagnitude < 1e-10f)
                return;
            var direction = axis.normalized;
            var reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            var side = Vector3.Cross(direction, reference).normalized * (thickness * 0.5f);
            var other = Vector3.Cross(direction, side).normalized * (thickness * 0.5f);

            var start = m_Vertices.Count;
            Vector3[] offsets = { side + other, side - other, -side - other, -side + other };
            foreach (var offset in offsets) m_Vertices.Add(a + offset);
            foreach (var offset in offsets) m_Vertices.Add(b + offset);
            for (var i = 0; i < 8; i++) m_Colors.Add(color);

            // Four side faces (culling is off in the shader, so winding doesn't matter) plus end caps.
            for (var i = 0; i < 4; i++)
            {
                var next = (i + 1) % 4;
                AddQuad(start + i, start + next, start + 4 + next, start + 4 + i);
            }
            AddQuad(start + 0, start + 1, start + 2, start + 3);
            AddQuad(start + 4, start + 5, start + 6, start + 7);
        }

        /// <summary>Wireframe box: 12 bars along the edges of a box centered at <paramref name="center"/>.</summary>
        public void AddWireBox(Vector3 center, Quaternion rotation, Vector3 size, float thickness, Color color)
        {
            var h = size * 0.5f;
            var corners = new Vector3[8];
            for (var i = 0; i < 8; i++)
            {
                var local = new Vector3((i & 1) == 0 ? -h.x : h.x, (i & 2) == 0 ? -h.y : h.y, (i & 4) == 0 ? -h.z : h.z);
                corners[i] = center + rotation * local;
            }
            int[,] edges =
            {
                { 0, 1 }, { 2, 3 }, { 4, 5 }, { 6, 7 }, // along x
                { 0, 2 }, { 1, 3 }, { 4, 6 }, { 5, 7 }, // along y
                { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }, // along z
            };
            for (var e = 0; e < 12; e++)
                AddBar(corners[edges[e, 0]], corners[edges[e, 1]], thickness, color);
        }

        /// <summary>Bar with a small pyramid head at <paramref name="to"/>.</summary>
        public void AddArrow(Vector3 from, Vector3 to, float thickness, Color color)
        {
            var axis = to - from;
            var length = axis.magnitude;
            if (length < 1e-5f)
                return;
            var direction = axis / length;
            var headLength = Mathf.Min(length * 0.3f, thickness * 8f);
            var headBase = to - direction * headLength;
            AddBar(from, headBase, thickness, color);

            var reference = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.9f ? Vector3.right : Vector3.up;
            var side = Vector3.Cross(direction, reference).normalized * (thickness * 2f);
            var other = Vector3.Cross(direction, side).normalized * (thickness * 2f);
            var start = m_Vertices.Count;
            m_Vertices.Add(headBase + side);
            m_Vertices.Add(headBase + other);
            m_Vertices.Add(headBase - side);
            m_Vertices.Add(headBase - other);
            m_Vertices.Add(to);
            for (var i = 0; i < 5; i++) m_Colors.Add(color);
            for (var i = 0; i < 4; i++)
            {
                m_Indices.Add(start + i);
                m_Indices.Add(start + (i + 1) % 4);
                m_Indices.Add(start + 4);
            }
            AddQuad(start, start + 1, start + 2, start + 3);
        }

        /// <summary>Red/green/blue bars along a pose's local X/Y/Z.</summary>
        public void AddAxes(Pose pose, float length, float thickness)
        {
            AddArrow(pose.position, pose.position + pose.rotation * Vector3.right * length, thickness, new Color(0.95f, 0.2f, 0.2f));
            AddArrow(pose.position, pose.position + pose.rotation * Vector3.up * length, thickness, new Color(0.2f, 0.9f, 0.2f));
            AddArrow(pose.position, pose.position + pose.rotation * Vector3.forward * length, thickness, new Color(0.25f, 0.45f, 1f));
        }

        /// <summary>Writes the accumulated geometry into <paramref name="mesh"/> (in the mesh owner's space).</summary>
        public void ApplyTo(Mesh mesh)
        {
            mesh.Clear();
            mesh.indexFormat = m_Vertices.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(m_Vertices);
            mesh.SetColors(m_Colors);
            mesh.SetTriangles(m_Indices, 0);
            mesh.RecalculateBounds();
        }

        void AddQuad(int a, int b, int c, int d)
        {
            m_Indices.Add(a); m_Indices.Add(b); m_Indices.Add(c);
            m_Indices.Add(a); m_Indices.Add(c); m_Indices.Add(d);
        }
    }
}
