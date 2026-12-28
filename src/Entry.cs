using System;

namespace BeaverKit
{
    /// <summary>Something that a mod added under an id. When it throws, it alone is off until the next load, and the game goes on.</summary>
    internal class Entry
    {
        internal readonly string Id;
        internal readonly int Priority;

        internal Entry(string id, int priority = 0)
        {
            if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("Package Beaver: an id is missing.");
            Id = id;
            Priority = priority;
        }

        internal bool Broken { get; private set; }

        internal T Run<T>(Func<T> call, T otherwise)
        {
            if (Broken) return otherwise;
            try
            {
                return call();
            }
            catch (Exception error)
            {
                Broken = true;
                Log.Problem($"{Id} is off until the next load, it failed: {error}");
                return otherwise;
            }
        }

        /// <summary>For events: every listener gets its turn, also when one before it fails.</summary>
        internal static void Tell<T>(Action<T> listeners, T what, string name)
        {
            if (listeners == null) return;
            foreach (Action<T> listener in listeners.GetInvocationList())
            {
                try
                {
                    listener(what);
                }
                catch (Exception error)
                {
                    Log.Problem($"a mod that listens to {name} failed ({listener.Method.DeclaringType}): {error}");
                }
            }
        }
    }
}
