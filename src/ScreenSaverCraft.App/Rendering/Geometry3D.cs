using System;
using System.Collections.Generic;

namespace ScreenSaverCraft.App.Rendering;

/// <summary>소프트웨어 3D 렌더에 필요한 최소 벡터 연산.</summary>
internal readonly record struct Vec3(double X, double Y, double Z)
{
    public static Vec3 operator +(Vec3 a, Vec3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static Vec3 operator -(Vec3 a, Vec3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static Vec3 operator *(Vec3 v, double scale) => new(v.X * scale, v.Y * scale, v.Z * scale);

    public double Length => Math.Sqrt(X * X + Y * Y + Z * Z);

    public Vec3 Normalized()
    {
        var length = Length;
        return length < 1e-9 ? new Vec3(0, 0, 1) : this * (1 / length);
    }

    public static double Dot(Vec3 a, Vec3 b) => a.X * b.X + a.Y * b.Y + a.Z * b.Z;

    public static Vec3 Cross(Vec3 a, Vec3 b) => new(
        a.Y * b.Z - a.Z * b.Y,
        a.Z * b.X - a.X * b.Z,
        a.X * b.Y - a.Y * b.X);
}

internal readonly record struct Face3(int A, int B, int C);

/// <summary>정점과 삼각형 목록만 담는 단순 메시.</summary>
internal sealed class Mesh3D
{
    public List<Vec3> Vertices { get; } = [];
    public List<Face3> Faces { get; } = [];
    /// <summary>면이 공유하는 모서리만 모은 목록. 와이어프레임에서 같은 선을 세 번 그리지 않는다.</summary>
    public List<(int A, int B)> Edges { get; } = [];
}

/// <summary>
/// 외부 모델 파일 없이 도형·은하·입자 구름을 코드로 만든다.
/// 모델 개수가 늘어나도 전체 삼각형 수가 MaxFaces를 넘지 않도록 세그먼트를 줄인다.
/// </summary>
internal static class Geometry3D
{
    private const int MaxFaces = 1200;

    public static Mesh3D CreateModel(string kind, int modelCount)
    {
        var budget = Math.Clamp((int)Math.Floor(Math.Sqrt(MaxFaces / (double)Math.Max(1, modelCount))), 6, 28);
        var mesh = NormalizeKind(kind) switch
        {
            "knot" => Knot(budget, Math.Max(5, budget / 2)),
            "sphere" => Sphere(Math.Max(6, budget / 2), budget),
            "cube" => Cube(),
            "icosa" => Icosahedron(),
            _ => Torus(budget, Math.Max(5, budget / 2))
        };
        EnsureOutwardWinding(mesh);
        BuildEdges(mesh);
        return mesh;
    }

    private static void BuildEdges(Mesh3D mesh)
    {
        var seen = new HashSet<long>();
        foreach (var face in mesh.Faces)
        {
            AddEdge(mesh, seen, face.A, face.B);
            AddEdge(mesh, seen, face.B, face.C);
            AddEdge(mesh, seen, face.C, face.A);
        }
    }

    private static void AddEdge(Mesh3D mesh, HashSet<long> seen, int a, int b)
    {
        var low = Math.Min(a, b);
        var high = Math.Max(a, b);
        var key = ((long)low << 32) | (uint)high;
        if (seen.Add(key)) mesh.Edges.Add((low, high));
    }

    /// <summary>
    /// 생성 방식마다 삼각형 감는 방향이 달라 후면 제거가 뒤집히지 않도록
    /// 면 중심과 법선의 상관으로 전체 메시의 방향을 한 번 맞춘다.
    /// </summary>
    private static void EnsureOutwardWinding(Mesh3D mesh)
    {
        double total = 0;
        foreach (var face in mesh.Faces)
        {
            var a = mesh.Vertices[face.A];
            var b = mesh.Vertices[face.B];
            var c = mesh.Vertices[face.C];
            var center = (a + b + c) * (1.0 / 3);
            total += Vec3.Dot(Vec3.Cross(b - a, c - a), center);
        }
        if (total >= 0) return;
        for (var i = 0; i < mesh.Faces.Count; i++)
        {
            var face = mesh.Faces[i];
            mesh.Faces[i] = new Face3(face.A, face.C, face.B);
        }
    }

    /// <summary>AI나 오래된 프로젝트가 낯선 값을 보내도 항상 정의된 도형을 만든다.</summary>
    public static string NormalizeKind(string? kind) => kind switch
    {
        "knot" or "sphere" or "cube" or "icosa" or "random" => kind,
        _ => "torus"
    };

    private static Mesh3D Torus(int segments, int tubeSegments)
    {
        var mesh = new Mesh3D();
        const double radius = 1.0;
        const double tube = 0.42;
        for (var i = 0; i < segments; i++)
        {
            var angle = i / (double)segments * Math.PI * 2;
            for (var j = 0; j < tubeSegments; j++)
            {
                var around = j / (double)tubeSegments * Math.PI * 2;
                var ring = radius + tube * Math.Cos(around);
                mesh.Vertices.Add(new Vec3(
                    ring * Math.Cos(angle),
                    ring * Math.Sin(angle),
                    tube * Math.Sin(around)));
            }
        }
        AddGridFaces(mesh, segments, tubeSegments);
        return mesh;
    }

    private static Mesh3D Knot(int segments, int tubeSegments)
    {
        var mesh = new Mesh3D();
        const double tube = 0.22;
        for (var i = 0; i < segments; i++)
        {
            var t = i / (double)segments * Math.PI * 2;
            var center = KnotPoint(t);
            var ahead = KnotPoint(t + 0.01);
            var tangent = (ahead - center).Normalized();
            var radial = new Vec3(center.X, center.Y, 0).Normalized();
            var side = Vec3.Cross(tangent, radial).Normalized();
            for (var j = 0; j < tubeSegments; j++)
            {
                var around = j / (double)tubeSegments * Math.PI * 2;
                mesh.Vertices.Add(center + radial * (tube * Math.Cos(around)) +
                                  side * (tube * Math.Sin(around)));
            }
        }
        AddGridFaces(mesh, segments, tubeSegments);
        return mesh;
    }

    private static Vec3 KnotPoint(double t)
    {
        var radius = 0.72 + 0.34 * Math.Cos(3 * t);
        return new Vec3(radius * Math.Cos(2 * t), radius * Math.Sin(2 * t), 0.34 * Math.Sin(3 * t));
    }

    private static Mesh3D Sphere(int latitude, int longitude)
    {
        var mesh = new Mesh3D();
        for (var lat = 0; lat <= latitude; lat++)
        {
            var phi = lat / (double)latitude * Math.PI;
            for (var lon = 0; lon < longitude; lon++)
            {
                var theta = lon / (double)longitude * Math.PI * 2;
                mesh.Vertices.Add(new Vec3(
                    1.15 * Math.Sin(phi) * Math.Cos(theta),
                    1.15 * Math.Sin(phi) * Math.Sin(theta),
                    1.15 * Math.Cos(phi)));
            }
        }
        for (var lat = 0; lat < latitude; lat++)
            for (var lon = 0; lon < longitude; lon++)
            {
                var next = (lon + 1) % longitude;
                var a = lat * longitude + lon;
                var b = lat * longitude + next;
                var c = (lat + 1) * longitude + next;
                var d = (lat + 1) * longitude + lon;
                if (lat > 0) mesh.Faces.Add(new Face3(a, b, c));
                if (lat < latitude - 1) mesh.Faces.Add(new Face3(a, c, d));
            }
        return mesh;
    }

    private static Mesh3D Cube()
    {
        var mesh = new Mesh3D();
        const double s = 0.95;
        mesh.Vertices.AddRange(new[]
        {
            new Vec3(-s, -s, -s), new Vec3(s, -s, -s), new Vec3(s, s, -s), new Vec3(-s, s, -s),
            new Vec3(-s, -s, s), new Vec3(s, -s, s), new Vec3(s, s, s), new Vec3(-s, s, s)
        });
        int[][] faces =
        [
            [0, 1, 2, 3], [4, 7, 6, 5], [0, 4, 5, 1],
            [3, 2, 6, 7], [0, 3, 7, 4], [1, 5, 6, 2]
        ];
        foreach (var face in faces)
        {
            mesh.Faces.Add(new Face3(face[0], face[1], face[2]));
            mesh.Faces.Add(new Face3(face[0], face[2], face[3]));
        }
        return mesh;
    }

    private static Mesh3D Icosahedron()
    {
        var mesh = new Mesh3D();
        var g = (1 + Math.Sqrt(5)) / 2;
        mesh.Vertices.AddRange(new[]
        {
            new Vec3(-1, g, 0), new Vec3(1, g, 0), new Vec3(-1, -g, 0), new Vec3(1, -g, 0),
            new Vec3(0, -1, g), new Vec3(0, 1, g), new Vec3(0, -1, -g), new Vec3(0, 1, -g),
            new Vec3(g, 0, -1), new Vec3(g, 0, 1), new Vec3(-g, 0, -1), new Vec3(-g, 0, 1)
        });
        int[][] faces =
        [
            [0, 11, 5], [0, 5, 1], [0, 1, 7], [0, 7, 10], [0, 10, 11],
            [1, 5, 9], [5, 11, 4], [11, 10, 2], [10, 7, 6], [7, 1, 8],
            [3, 9, 4], [3, 4, 2], [3, 2, 6], [3, 6, 8], [3, 8, 9],
            [4, 9, 5], [2, 4, 11], [6, 2, 10], [8, 6, 7], [9, 8, 1]
        ];
        foreach (var face in faces)
            mesh.Faces.Add(new Face3(face[0], face[1], face[2]));
        return mesh;
    }

    private static void AddGridFaces(Mesh3D mesh, int segments, int tubeSegments)
    {
        for (var i = 0; i < segments; i++)
        {
            var next = (i + 1) % segments;
            for (var j = 0; j < tubeSegments; j++)
            {
                var down = (j + 1) % tubeSegments;
                var a = i * tubeSegments + j;
                var b = next * tubeSegments + j;
                var c = next * tubeSegments + down;
                var d = i * tubeSegments + down;
                mesh.Faces.Add(new Face3(a, b, c));
                mesh.Faces.Add(new Face3(a, c, d));
            }
        }
    }

    public static List<Vec3> CreateGalaxy(int count, int arms, Random random)
    {
        var points = new List<Vec3>(Math.Clamp(count, 1, 800));
        var armCount = Math.Clamp(arms, 2, 8);
        var total = points.Capacity;
        for (var i = 0; i < total; i++)
        {
            var arm = i % armCount;
            var progress = i / (double)Math.Max(1, total - 1);
            var radius = 0.18 + 1.85 * Math.Pow(progress, 0.78);
            var jitter = (random.NextDouble() - 0.5) * (0.12 + radius * 0.1);
            var angle = arm / (double)armCount * Math.PI * 2 + radius * 1.9 + jitter;
            points.Add(new Vec3(
                Math.Cos(angle) * radius,
                Math.Sin(angle) * radius * 0.78,
                (random.NextDouble() - 0.5) * (0.5 - progress * 0.25)));
        }
        return points;
    }

    public static List<Vec3> CreateParticles(int count, string mode, Random random)
    {
        var points = new List<Vec3>(Math.Clamp(count, 1, 800));
        var total = points.Capacity;
        for (var i = 0; i < total; i++)
        {
            Vec3 point;
            switch (mode)
            {
                case "vortex":
                {
                    var height = random.NextDouble() * 3 - 1.5;
                    var angle = height * 2.2 + random.NextDouble() * Math.PI * 2;
                    var radius = 0.4 + random.NextDouble() * 1.6;
                    point = new Vec3(Math.Cos(angle) * radius, Math.Sin(angle) * radius, height);
                    break;
                }
                case "fountain":
                    point = new Vec3(
                        random.NextDouble() * 4 - 2,
                        random.NextDouble() * 4 - 2,
                        random.NextDouble() * 3 - 1);
                    break;
                default:
                {
                    var theta = random.NextDouble() * Math.PI * 2;
                    var phi = Math.Acos(2 * random.NextDouble() - 1);
                    var radius = 1.3 + random.NextDouble() * 0.9;
                    point = new Vec3(
                        Math.Sin(phi) * Math.Cos(theta) * radius,
                        Math.Sin(phi) * Math.Sin(theta) * radius,
                        Math.Cos(phi) * radius);
                    break;
                }
            }
            points.Add(point);
        }
        return points;
    }
}
