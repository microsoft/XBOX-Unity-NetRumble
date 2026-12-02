using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using IlScan.IL;
using IlScan.Metadata;

namespace IlScan.Analysis;

/// <summary>
/// Finds the instructions of a method that run only on an exception path: inside a catch, filter or fault handler, or
/// in a block from which every path ends in <c>throw</c>, <c>rethrow</c> or a call to a method that never returns
/// normally (a method without <c>ret</c>, such as a throw helper).
/// </summary>
public sealed class ExceptionPaths
{
    private readonly MethodBodies _bodies;
    private readonly MemberResolver _members;
    private readonly Dictionary<MethodDefinitionRef, bool[]> _flags = new();
    private readonly Dictionary<MethodDefinitionRef, bool> _neverReturns = new();

    public ExceptionPaths(MethodBodies bodies, MemberResolver members)
    {
        _bodies = bodies;
        _members = members;
    }

    public bool IsOnExceptionPath(DecodedMethod method, int index)
    {
        if (!_flags.TryGetValue(method.Method, out bool[]? flags))
        {
            flags = Compute(method);
            _flags[method.Method] = flags;
        }

        return flags[index];
    }

    /// <summary>True when the method has an IL body without <c>ret</c>: it can only throw (or never end).</summary>
    public bool NeverReturns(MethodDefinitionRef method)
    {
        if (!_neverReturns.TryGetValue(method, out bool never))
        {
            DecodedMethod? body = _bodies.Find(method);
            never = body is not null && body.Instructions.All(instruction => instruction.Code != ILOpCode.Ret);
            _neverReturns[method] = never;
        }

        return never;
    }

    private bool[] Compute(DecodedMethod method)
    {
        var flags = new bool[method.Instructions.Length];
        var offsets = new Dictionary<int, int>(method.Instructions.Length);
        for (int index = 0; index < method.Instructions.Length; index++)
        {
            offsets[method.Instructions[index].Offset] = index;
        }

        IReadOnlyList<ExceptionRegion> regions = method.Module.GetMethodBody(method.Method.Definition).ExceptionRegions;
        MarkHandlers(method, regions, offsets, flags);
        MarkThrowOnlyBlocks(method, regions, offsets, flags);
        return flags;
    }

    private static void MarkHandlers(DecodedMethod method, IReadOnlyList<ExceptionRegion> regions, Dictionary<int, int> offsets, bool[] flags)
    {
        foreach (ExceptionRegion region in regions)
        {
            if (region.Kind == ExceptionRegionKind.Finally)
            {
                continue;
            }

            int start = region.Kind == ExceptionRegionKind.Filter ? region.FilterOffset : region.HandlerOffset;
            int end = region.HandlerOffset + region.HandlerLength;
            if (!offsets.TryGetValue(start, out int first))
            {
                continue;
            }

            for (int index = first; index < flags.Length && method.Instructions[index].Offset < end; index++)
            {
                flags[index] = true;
            }
        }
    }

    private void MarkThrowOnlyBlocks(DecodedMethod method, IReadOnlyList<ExceptionRegion> regions, Dictionary<int, int> offsets, bool[] flags)
    {
        List<Block> blocks = SplitBlocks(method, regions, offsets);
        var throwOnly = blocks.Select(block => block.Ends == BlockEnd.Throws || CallsNeverReturning(method, block)).ToArray();
        bool changed = true;
        while (changed)
        {
            changed = false;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (!throwOnly[i] && blocks[i].Ends == BlockEnd.Continues && blocks[i].Successors.Count > 0
                    && blocks[i].Successors.All(successor => throwOnly[successor]))
                {
                    throwOnly[i] = true;
                    changed = true;
                }
            }
        }

        for (int i = 0; i < blocks.Count; i++)
        {
            if (throwOnly[i])
            {
                for (int index = blocks[i].First; index <= blocks[i].Last; index++)
                {
                    flags[index] = true;
                }
            }
        }
    }

    private bool CallsNeverReturning(DecodedMethod method, Block block)
    {
        for (int index = block.First; index <= block.Last; index++)
        {
            ILInstruction instruction = method.Instructions[index];
            if (instruction.Code is ILOpCode.Call or ILOpCode.Callvirt
                && _members.ResolveMethod(method.Module, instruction.TokenHandle, method.Generics).Definition is MethodDefinitionRef target
                && NeverReturns(target))
            {
                return true;
            }
        }

        return false;
    }

    private static List<Block> SplitBlocks(DecodedMethod method, IReadOnlyList<ExceptionRegion> regions, Dictionary<int, int> offsets)
    {
        int count = method.Instructions.Length;
        var leaders = new SortedSet<int> { 0 };
        foreach (ExceptionRegion region in regions)
        {
            foreach (int offset in new[] { region.TryOffset, region.TryOffset + region.TryLength, region.HandlerOffset, region.HandlerOffset + region.HandlerLength })
            {
                AddLeader(leaders, offsets, offset);
            }

            if (region.Kind == ExceptionRegionKind.Filter)
            {
                AddLeader(leaders, offsets, region.FilterOffset);
            }
        }

        for (int index = 0; index < count; index++)
        {
            ILInstruction instruction = method.Instructions[index];
            if (EndsBlock(instruction) && index + 1 < count)
            {
                leaders.Add(index + 1);
            }

            foreach (int target in instruction.BranchTargets)
            {
                AddLeader(leaders, offsets, target);
            }
        }

        int[] starts = leaders.ToArray();
        var blockOf = new int[count];
        for (int b = 0; b < starts.Length; b++)
        {
            int end = b + 1 < starts.Length ? starts[b + 1] : count;
            for (int index = starts[b]; index < end; index++)
            {
                blockOf[index] = b;
            }
        }

        var blocks = new List<Block>(starts.Length);
        for (int b = 0; b < starts.Length; b++)
        {
            int last = (b + 1 < starts.Length ? starts[b + 1] : count) - 1;
            blocks.Add(MakeBlock(method.Instructions[last], starts[b], last, b + 1 < starts.Length ? b + 1 : -1, offsets, blockOf));
        }

        return blocks;
    }

    private static Block MakeBlock(ILInstruction terminal, int first, int last, int nextBlock, Dictionary<int, int> offsets, int[] blockOf)
    {
        var successors = new List<int>();
        BlockEnd ends = BlockEnd.Continues;
        switch (terminal.OpCode.FlowControl)
        {
            case FlowControl.Throw:
                ends = BlockEnd.Throws;
                break;
            case FlowControl.Return:
                // ret leaves normally; endfinally and endfilter continue somewhere the IL does not name.
                ends = BlockEnd.Leaves;
                break;
            case FlowControl.Branch:
                AddSuccessors(successors, terminal.BranchTargets, offsets, blockOf);
                break;
            case FlowControl.Cond_Branch:
                AddSuccessors(successors, terminal.BranchTargets, offsets, blockOf);
                AddFallThrough(successors, nextBlock);
                break;
            default:
                AddFallThrough(successors, nextBlock);
                break;
        }

        return new Block(first, last, ends, successors);
    }

    private static void AddSuccessors(List<int> successors, IEnumerable<int> targets, Dictionary<int, int> offsets, int[] blockOf)
    {
        foreach (int target in targets)
        {
            if (offsets.TryGetValue(target, out int index))
            {
                successors.Add(blockOf[index]);
            }
        }
    }

    private static void AddFallThrough(List<int> successors, int nextBlock)
    {
        if (nextBlock >= 0)
        {
            successors.Add(nextBlock);
        }
    }

    private static void AddLeader(SortedSet<int> leaders, Dictionary<int, int> offsets, int offset)
    {
        if (offsets.TryGetValue(offset, out int index))
        {
            leaders.Add(index);
        }
    }

    private static bool EndsBlock(ILInstruction instruction) => instruction.OpCode.FlowControl
        is FlowControl.Branch or FlowControl.Cond_Branch or FlowControl.Return or FlowControl.Throw;

    private enum BlockEnd
    {
        /// <summary>Control goes on to the successor blocks.</summary>
        Continues,

        /// <summary>throw or rethrow.</summary>
        Throws,

        /// <summary>ret, endfinally or endfilter.</summary>
        Leaves,
    }

    private sealed record Block(int First, int Last, BlockEnd Ends, IReadOnlyList<int> Successors);
}
