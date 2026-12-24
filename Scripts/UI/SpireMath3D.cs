using Godot;

namespace ShopHeist.UI;

/// <summary>
/// 轻量纯托管 3D 向量/四元数与多面体网格构造器（零外部资产、零 .pck）：
/// - 正二十面体（D20，20 个等边三角形倒角面）
/// - 五角偏方面体（D10，10 个风筝形倒角面，用于十位 + 个位双百分骰）
/// 每个面均预计算外法线、内切凹槽倒角顶点与“正对镜头且字正腔圆”的精确对齐四元数。
/// </summary>
internal static class SpireMath3D
{
	public readonly record struct Vec3(float X, float Y, float Z)
	{
		public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
		public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
		public static Vec3 operator *(Vec3 a, float s) => new(a.X * s, a.Y * s, a.Z * s);

		public float Length() => MathF.Sqrt(X * X + Y * Y + Z * Z);

		public Vec3 Normalized()
		{
			float len = Length();
			return len > 1e-6f ? new Vec3(X / len, Y / len, Z / len) : new Vec3(0f, 0f, 1f);
		}

		public static float Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

		public static Vec3 Cross(Vec3 a, Vec3 b) => new(
			a.Y * b.Z - a.Z * b.Y,
			a.Z * b.X - a.X * b.Z,
			a.X * b.Y - a.Y * b.X);
	}

	public readonly record struct Quat(float X, float Y, float Z, float W)
	{
		public static readonly Quat Identity = new(0f, 0f, 0f, 1f);

		public Quat Normalized()
		{
			float len = MathF.Sqrt(X * X + Y * Y + Z * Z + W * W);
			return len > 1e-6f ? new Quat(X / len, Y / len, Z / len, W / len) : Identity;
		}

		public static Quat operator *(Quat a, Quat b) => new(
			a.W * b.X + a.X * b.W + a.Y * b.Z - a.Z * b.Y,
			a.W * b.Y - a.X * b.Z + a.Y * b.W + a.Z * b.X,
			a.W * b.Z + a.X * b.Y - a.Y * b.X + a.Z * b.W,
			a.W * b.W - a.X * b.X - a.Y * b.Y - a.Z * b.Z);

		public static Quat FromAxisAngle(Vec3 axis, float radians)
		{
			Vec3 n = axis.Normalized();
			float half = radians * 0.5f;
			float s = MathF.Sin(half);
			return new Quat(n.X * s, n.Y * s, n.Z * s, MathF.Cos(half));
		}

		public Vec3 Rotate(Vec3 p)
		{
			float ix = W * p.X + Y * p.Z - Z * p.Y;
			float iy = W * p.Y + Z * p.X - X * p.Z;
			float iz = W * p.Z + X * p.Y - Y * p.X;
			float iw = -X * p.X - Y * p.Y - Z * p.Z;
			return new Vec3(
				ix * W + iw * -X + iy * -Z - iz * -Y,
				iy * W + iw * -Y + iz * -X - ix * -Z,
				iz * W + iw * -Z + ix * -Y - iy * -X);
		}

		/// <summary>构造将局部右手正交基 (u, v, n) 精确旋转至相机基 (+X, +Y, +Z) 的四元数。</summary>
		public static Quat FromBasisToCamera(Vec3 u, Vec3 v, Vec3 n)
		{
			float m00 = u.X, m01 = u.Y, m02 = u.Z;
			float m10 = v.X, m11 = v.Y, m12 = v.Z;
			float m20 = n.X, m21 = n.Y, m22 = n.Z;
			float tr = m00 + m11 + m22;
			float x, y, z, w;

			if (tr > 0f)
			{
				float s = MathF.Sqrt(tr + 1f) * 2f;
				w = 0.25f * s;
				x = (m21 - m12) / s;
				y = (m02 - m20) / s;
				z = (m10 - m01) / s;
			}
			else if (m00 > m11 && m00 > m22)
			{
				float s = MathF.Sqrt(1f + m00 - m11 - m22) * 2f;
				w = (m21 - m12) / s;
				x = 0.25f * s;
				y = (m01 + m10) / s;
				z = (m02 + m20) / s;
			}
			else if (m11 > m22)
			{
				float s = MathF.Sqrt(1f + m11 - m00 - m22) * 2f;
				w = (m02 - m20) / s;
				x = (m01 + m10) / s;
				y = 0.25f * s;
				z = (m12 + m21) / s;
			}
			else
			{
				float s = MathF.Sqrt(1f + m22 - m00 - m11) * 2f;
				w = (m10 - m01) / s;
				x = (m02 + m20) / s;
				y = (m12 + m21) / s;
				z = 0.25f * s;
			}

			return new Quat(x, y, z, w).Normalized();
		}
	}

	public sealed class PolyFace3D
	{
		public int[] VertexIndices { get; }
		public Vec3[] InsetVertices { get; }
		public Vec3 Center { get; }
		public Vec3 Normal { get; }
		public Vec3 TangentU { get; }
		public Vec3 TangentV { get; }
		public Quat AlignToCamera { get; }
		public string DefaultLabel { get; }
		public float PatinaOffset { get; }

		public PolyFace3D(
			int[] vertexIndices,
			Vec3[] insetVertices,
			Vec3 center,
			Vec3 normal,
			Vec3 tangentU,
			Vec3 tangentV,
			Quat alignToCamera,
			string defaultLabel,
			float patinaOffset)
		{
			VertexIndices = vertexIndices;
			InsetVertices = insetVertices;
			Center = center;
			Normal = normal;
			TangentU = tangentU;
			TangentV = tangentV;
			AlignToCamera = alignToCamera;
			DefaultLabel = defaultLabel;
			PatinaOffset = patinaOffset;
		}
	}

	public sealed class PolyMesh3D
	{
		public Vec3[] Vertices { get; }
		public PolyFace3D[] Faces { get; }
		public float LabelScale { get; }

		public PolyMesh3D(Vec3[] vertices, PolyFace3D[] faces, float labelScale)
		{
			Vertices = vertices;
			Faces = faces;
			LabelScale = labelScale;
		}
	}

	public static readonly PolyMesh3D D20Mesh = CreateIcosahedron();
	public static readonly PolyMesh3D D10TensMesh = CreateD10(isTens: true);
	public static readonly PolyMesh3D D10OnesMesh = CreateD10(isTens: false);

	private static PolyMesh3D CreateIcosahedron()
	{
		float phi = (1f + MathF.Sqrt(5f)) * 0.5f;
		Vec3[] verts =
		{
			new Vec3(-1f, phi, 0f).Normalized(),
			new Vec3(1f, phi, 0f).Normalized(),
			new Vec3(-1f, -phi, 0f).Normalized(),
			new Vec3(1f, -phi, 0f).Normalized(),
			new Vec3(0f, -1f, phi).Normalized(),
			new Vec3(0f, 1f, phi).Normalized(),
			new Vec3(0f, -1f, -phi).Normalized(),
			new Vec3(0f, 1f, -phi).Normalized(),
			new Vec3(phi, 0f, -1f).Normalized(),
			new Vec3(phi, 0f, 1f).Normalized(),
			new Vec3(-phi, 0f, -1f).Normalized(),
			new Vec3(-phi, 0f, 1f).Normalized()
		};

		int[][] rawFaces =
		{
			new[] { 0, 11, 5 }, new[] { 0, 5, 1 }, new[] { 0, 1, 7 }, new[] { 0, 7, 10 }, new[] { 0, 10, 11 },
			new[] { 1, 5, 9 }, new[] { 5, 11, 4 }, new[] { 11, 10, 2 }, new[] { 10, 7, 6 }, new[] { 7, 1, 8 },
			new[] { 3, 9, 4 }, new[] { 3, 4, 2 }, new[] { 3, 2, 6 }, new[] { 3, 6, 8 }, new[] { 3, 8, 9 },
			new[] { 4, 9, 5 }, new[] { 2, 4, 11 }, new[] { 6, 2, 10 }, new[] { 8, 6, 7 }, new[] { 9, 8, 1 }
		};

		string[] labels =
		{
			"34", "17", "82", "09", "64", "51", "28", "93", "40", "76",
			"12", "88", "05", "59", "23", "97", "46", "68", "15", "71"
		};

		return new PolyMesh3D(verts, FinalizeFaces(verts, rawFaces, labels), labelScale: 0.37f);
	}

	private static PolyMesh3D CreateD10(bool isTens)
	{
		const float h = 1.07f;
		const float r = 0.96f;
		const float d = 0.13f;

		var verts = new Vec3[12];
		verts[0] = new Vec3(0f, h, 0f);
		verts[1] = new Vec3(0f, -h, 0f);

		for (int k = 0; k < 5; k++)
		{
			float a = k * (Mathf.Tau / 5f);
			verts[2 + k] = new Vec3(MathF.Cos(a) * r, d, MathF.Sin(a) * r);
		}

		for (int k = 0; k < 5; k++)
		{
			float a = (k + 0.5f) * (Mathf.Tau / 5f);
			verts[7 + k] = new Vec3(MathF.Cos(a) * r, -d, MathF.Sin(a) * r);
		}

		var rawFaces = new int[10][];
		for (int k = 0; k < 5; k++)
		{
			int u0 = 2 + k;
			int u1 = 2 + ((k + 1) % 5);
			int l0 = 7 + k;
			int l1 = 7 + ((k + 1) % 5);
			rawFaces[k * 2] = new[] { 0, u0, l0, u1 };
			rawFaces[k * 2 + 1] = new[] { 1, l1, u1, l0 };
		}

		string[] labels = isTens
			? new[] { "00", "10", "20", "30", "40", "50", "60", "70", "80", "90" }
			: new[] { "0", "1", "2", "3", "4", "5", "6", "7", "8", "9" };

		return new PolyMesh3D(verts, FinalizeFaces(verts, rawFaces, labels), labelScale: 0.42f);
	}

	private static PolyFace3D[] FinalizeFaces(Vec3[] verts, int[][] rawFaces, string[] labels)
	{
		var result = new PolyFace3D[rawFaces.Length];
		for (int fi = 0; fi < rawFaces.Length; fi++)
		{
			int[] idxs = (int[])rawFaces[fi].Clone();
			var center = new Vec3(0f, 0f, 0f);
			for (int i = 0; i < idxs.Length; i++)
			{
				center += verts[idxs[i]];
			}
			center *= 1f / idxs.Length;

			Vec3 n = Vec3.Cross(verts[idxs[1]] - verts[idxs[0]], verts[idxs[2]] - verts[idxs[0]]).Normalized();
			if (Vec3.Dot(n, center) < 0f)
			{
				Array.Reverse(idxs);
				n *= -1f;
			}

			var inset = new Vec3[idxs.Length];
			for (int i = 0; i < idxs.Length; i++)
			{
				inset[i] = center + (verts[idxs[i]] - center) * 0.78f;
			}

			Vec3 upHint = verts[idxs[0]] - center;
			Vec3 u = Vec3.Cross(upHint, n).Normalized();
			Vec3 v = Vec3.Cross(n, u).Normalized();
			Quat align = Quat.FromBasisToCamera(u, v, n);
			float patina = (((fi * 37 + 13) % 19) / 19f - 0.5f) * 0.08f;

			result[fi] = new PolyFace3D(idxs, inset, center, n, u, v, align, labels[fi % labels.Length], patina);
		}

		return result;
	}
}
