using System;
using System.Collections;
using System.Collections.Generic;
using Random = UnityEngine.Random;

namespace DailySeeds.Determinism
{
    /// <summary>Receives generation progress from <see cref="SeededCoroutine"/>.</summary>
    internal interface IGenerationObserver
    {
        /// <summary>A nested generation coroutine is about to start (same frame as the previous step).</summary>
        void OnStageStarting(string stage);

        /// <summary>A nested generation coroutine has finished.</summary>
        void OnStageCompleted(string stage);

        void OnCompleted();
    }

    /// <summary>
    /// Wraps a (possibly nested) coroutine so that every step runs on a private UnityEngine.Random
    /// stream. The game's generation is spread over many frames and other scripts consume the
    /// global Random in between; swapping Random.state around each MoveNext isolates the
    /// generator from them, making the result depend only on the seeds set by the stage prefixes.
    ///
    /// Nested IEnumerators yielded by the inner routine are flattened and driven here, otherwise
    /// Unity would run them itself outside of the swapped state. Every other yield instruction
    /// (null, WaitUntil, WaitForSeconds...) is passed through to Unity unchanged.
    /// </summary>
    internal sealed class SeededCoroutine : IEnumerator
    {
        private readonly Stack<IEnumerator> _stack = new Stack<IEnumerator>();
        private readonly IGenerationObserver _observer;
        private Random.State _state;
        private bool _completed;

        public object Current { get; private set; }

        /// <summary>True while a seeded generation step runs (StageSeeder seeds stages only then).</summary>
        public static bool InGeneration => _depth > 0;

        private static int _depth;

        /// <summary>Starts the private stream from <paramref name="seed"/>; StageSeeder reseeds it at every stage.</summary>
        public SeededCoroutine(IEnumerator inner, int seed, IGenerationObserver observer)
        {
            _stack.Push(inner);
            _observer = observer;
            Random.State outer = Random.state;
            Random.InitState(seed);
            _state = Random.state;
            Random.state = outer;
        }

        /// <summary>
        /// Readable stage name. Compiler iterator types look like "&lt;WorldGenerateTerrain&gt;d__42";
        /// other mods' wrappers keep their own method names, which is fine for diagnostics.
        /// </summary>
        public static string StageName(IEnumerator e)
        {
            string name = e.GetType().Name;
            int open = name.IndexOf('<');
            int close = name.IndexOf('>');
            return open >= 0 && close > open ? name.Substring(open + 1, close - open - 1) : name;
        }

        public bool MoveNext()
        {
            if (_completed) return false;

            Random.State outer = Random.state;
            Random.state = _state;
            _depth++;
            try
            {
                while (_stack.Count > 0)
                {
                    IEnumerator top = _stack.Peek();
                    if (top.MoveNext())
                    {
                        object yielded = top.Current;
                        if (yielded is IEnumerator nested)
                        {
                            Notify(o => o.OnStageStarting(StageName(nested)));
                            _stack.Push(nested);
                            continue;
                        }
                        Current = yielded;
                        return true;
                    }
                    _stack.Pop();
                    if (_stack.Count > 0) Notify(o => o.OnStageCompleted(StageName(top)));
                }
            }
            finally
            {
                _depth--;
                _state = Random.state;
                Random.state = outer;
            }

            _completed = true;
            Current = null;
            Notify(o => o.OnCompleted());
            return false;
        }

        public void Reset() => throw new NotSupportedException();

        /// <summary>Observer code must not consume the generation stream: any Random use inside it is undone.</summary>
        private void Notify(Action<IGenerationObserver> call)
        {
            if (_observer == null) return;
            Random.State inner = Random.state;
            try
            {
                call(_observer);
            }
            catch (Exception ex)
            {
                Plugin.Log.LogError("Generation observer failed: " + ex);
            }
            finally
            {
                Random.state = inner;
            }
        }
    }
}
