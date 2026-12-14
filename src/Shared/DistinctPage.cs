using System.Reflection;

namespace RepoStack;

// Stream in source order. Stop the cursor as soon as the requested page is complete.
internal sealed class DistinctPage<T>(int? limit, int? offset, bool projection)
{
    private readonly HashSet<T> seen = new(projection ? ProjectionComparer.Instance : null);
    private readonly List<T> page = [];

    internal bool Add(T value)
    {
        if (seen.Add(value) && seen.Count > (offset ?? 0))
            page.Add(value);
        return page.Count == limit;
    }

    internal T[] ToArray() => page.ToArray();

    // Flat DTOs with reference equality need the same column-wise comparison as SQL DISTINCT.
    private sealed class ProjectionComparer : IEqualityComparer<T>
    {
        internal static readonly IEqualityComparer<T> Instance =
            typeof(T) == typeof(byte[]) ? (IEqualityComparer<T>)(object)BinaryComparer.Instance :
            typeof(T).IsClass && typeof(T) != typeof(object) && !typeof(T).IsArray && typeof(T).GetMethod(nameof(Equals), [typeof(object)])?.DeclaringType == typeof(object)
            && !typeof(IEquatable<T>).IsAssignableFrom(typeof(T))
                ? new ProjectionComparer() : EqualityComparer<T>.Default;

        private readonly Func<T, object?>[] members = typeof(T)
            .GetProperties(BindingFlags.Instance | BindingFlags.Public)
            .Where(p => p.CanRead && p.GetIndexParameters().Length == 0)
            .Select(p => (Func<T, object?>)(x => p.GetValue(x)))
            .Concat(typeof(T).GetFields(BindingFlags.Instance | BindingFlags.Public)
                .Select(f => (Func<T, object?>)(x => f.GetValue(x)))).ToArray();

        public bool Equals(T? x, T? y) => ReferenceEquals(x, y) ||
            x is not null && y is not null && members.All(get => ColumnEquals(get(x), get(y)));

        private static bool ColumnEquals(object? x, object? y) =>
            x is byte[] left && y is byte[] right
                ? BinaryComparer.Instance.Equals(left, right)
                : object.Equals(x, y);

        public int GetHashCode(T obj)
        {
            var hash = new HashCode();
            foreach (var get in members)
            {
                var value = get(obj);
                if (value is byte[] bytes)
                    hash.AddBytes(bytes);
                else
                    hash.Add(value);
            }
            return hash.ToHashCode();
        }
    }

    private sealed class BinaryComparer : IEqualityComparer<byte[]>
    {
        internal static readonly BinaryComparer Instance = new();

        public bool Equals(byte[]? x, byte[]? y) =>
            ReferenceEquals(x, y) || x is not null && y is not null && x.AsSpan().SequenceEqual(y);

        public int GetHashCode(byte[] obj)
        {
            var hash = new HashCode();
            hash.AddBytes(obj);
            return hash.ToHashCode();
        }
    }
}
