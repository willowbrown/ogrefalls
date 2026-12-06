// Pieces of .NET 6+ that Unity's .NET Standard 2.1 / C# 9 doesn't have, so the ported logic reads as it did.
using System;
using System.Collections.Generic;

namespace OgreFalls
{
    static class MathT
    {
        /// <summary>MathF.Tau (added in .NET 5).</summary>
        public const float Tau = 6.28318530717958647692f;
    }

    /// <summary>
    /// The parts of System.Collections.Generic.PriorityQueue (.NET 6) that WorldGen uses. Built exactly like .NET's:
    /// a 4-ary min-heap with the same sift-up and sift-down, so items with equal priority come out in the same order.
    /// That matters: road paths, and so the whole world, must come out identical to the raylib version's for the same
    /// seed, or saved games would load into a different world.
    /// </summary>
    sealed class PriorityQueue<TElement, TPriority>
    {
        const int Arity = 4, Log2Arity = 2;
        (TElement Element, TPriority Priority)[] _nodes = new (TElement, TPriority)[0];
        int _size;
        readonly IComparer<TPriority> _cmp = Comparer<TPriority>.Default;

        public int Count => _size;

        public void Enqueue(TElement element, TPriority priority)
        {
            int currentSize = _size;
            if (_nodes.Length == currentSize)
            {
                // .NET grows by 2x, at least by 4; growth doesn't change the order items come out in.
                int newCap = Math.Max(currentSize * 2, currentSize + 4);
                Array.Resize(ref _nodes, newCap);
            }
            _size = currentSize + 1;
            MoveUp((element, priority), currentSize);
        }

        public bool TryDequeue(out TElement element, out TPriority priority)
        {
            if (_size != 0)
            {
                (element, priority) = _nodes[0];
                RemoveRootNode();
                return true;
            }
            element = default!;
            priority = default!;
            return false;
        }

        public TElement Dequeue()
        {
            if (_size == 0) throw new InvalidOperationException("The queue is empty.");
            var element = _nodes[0].Element;
            RemoveRootNode();
            return element;
        }

        void RemoveRootNode()
        {
            int lastNodeIndex = --_size;
            if (lastNodeIndex > 0)
            {
                var lastNode = _nodes[lastNodeIndex];
                MoveDown(lastNode, 0);
            }
            _nodes[lastNodeIndex] = default;
        }

        static int GetParentIndex(int index) => (index - 1) >> Log2Arity;
        static int GetFirstChildIndex(int index) => (index << Log2Arity) + 1;

        void MoveUp((TElement Element, TPriority Priority) node, int nodeIndex)
        {
            var nodes = _nodes;
            while (nodeIndex > 0)
            {
                int parentIndex = GetParentIndex(nodeIndex);
                var parent = nodes[parentIndex];
                if (_cmp.Compare(node.Priority, parent.Priority) < 0)
                {
                    nodes[nodeIndex] = parent;
                    nodeIndex = parentIndex;
                }
                else break;
            }
            nodes[nodeIndex] = node;
        }

        void MoveDown((TElement Element, TPriority Priority) node, int nodeIndex)
        {
            var nodes = _nodes;
            int size = _size;
            int i;
            while ((i = GetFirstChildIndex(nodeIndex)) < size)
            {
                var minChild = nodes[i];
                int minChildIndex = i;
                int childIndexUpperBound = Math.Min(i + Arity, size);
                while (++i < childIndexUpperBound)
                {
                    var nextChild = nodes[i];
                    if (_cmp.Compare(nextChild.Priority, minChild.Priority) < 0)
                    {
                        minChild = nextChild;
                        minChildIndex = i;
                    }
                }
                if (_cmp.Compare(node.Priority, minChild.Priority) <= 0) break;
                nodes[nodeIndex] = minChild;
                nodeIndex = minChildIndex;
            }
            nodes[nodeIndex] = node;
        }
    }
}
