using System.Diagnostics;
using System.Runtime;
using System.Threading.Channels;
using OOMExample;

// ============================================================
//  OOM Example — System.Threading.Channels
//
//  Usage:
//    dotnet run              run all experiments
//    dotnet run -- 1         run experiment 1 only
//    dotnet run -- 2         run experiment 2 only
//    dotnet run -- 3         run experiment 3 only
//    dotnet run -- 4         run experiment 4 only
//
//  Docker:
//    ./run.sh                builds, runs each with --memory=128m
// ============================================================

if (args.Length == 0 || args[0] == "all")
{
    Console.WriteLine("=== EXPERIMENT 1 ===");
    Experiment1();
    Console.WriteLine("=== EXPERIMENT 2 ===");
    Experiment2();
    Console.WriteLine("=== EXPERIMENT 3 ===");
    Experiment3();
    Console.WriteLine("=== EXPERIMENT 4 ===");
    Experiment4().Wait();
}
else if (int.TryParse(args[0], out int exp))
{
    switch (exp)
    {
        case 1: Experiment1(); break;
        case 2: Experiment2(); break;
        case 3: Experiment3(); break;
        case 4: Experiment4().Wait(); break;
        default: Console.WriteLine($"Unknown experiment: {exp}"); break;
    }
}

Console.WriteLine();

// ============================================================
//  Helpers
// ============================================================

static void PrintMemory(string label)
{
    var gcInfo = GC.GetGCMemoryInfo();
    long total = GC.GetTotalMemory(false);
    long ws = Environment.WorkingSet;

    Console.WriteLine(
        $"  [{label}] " +
        $"GC={total / 1024 / 1024,4}MB  " +
        $"WorkingSet={ws / 1024 / 1024,4}MB  " +
        $"HeapSize={gcInfo.HeapSizeBytes / 1024 / 1024,4}MB  " +
        $"TotalAvailable={gcInfo.TotalAvailableMemoryBytes / 1024 / 1024,4}MB  " +
        $"Gen0={GC.CollectionCount(0)}  Gen1={GC.CollectionCount(1)}  Gen2={GC.CollectionCount(2)}");
}

// Scale attempt count to ~3x available memory, with a floor
static int ScaleItems(int bytesPerItem)
{
    long avail = GC.GetGCMemoryInfo().TotalAvailableMemoryBytes;
    long maxBytes = avail > 0 ? Math.Min(avail * 3, 4L * 1024 * 1024 * 1024) : 256L * 1024 * 1024;
    int count = (int)(maxBytes / bytesPerItem);
    return Math.Max(count, 500);
}

// ============================================================
//  Experiment 1: Large value type (4KB inline), Unbounded
// ============================================================
static void Experiment1()
{
    Console.WriteLine("| Large value type (4KB inline struct), Unbounded channel");
    Console.WriteLine("| Each write copies the full 4KB value into the channel buffer");
    Console.WriteLine("| CLR limit: value types in arrays must be <= 65535 bytes (array.cpp:0xffff)");
    Console.WriteLine("| Expected: OOM from ConcurrentQueue segment allocation (uncatchable?)");
    PrintMemory("Before");

    var channel = Channel.CreateUnbounded<LargeValueStruct>();
    int written = 0;
    int target = ScaleItems(LargeValueStruct.Size);

    try
    {
        for (int i = 0; i < target; i++)
        {
            try
            {
                var item = new LargeValueStruct();
                item.Touch();
                channel.Writer.TryWrite(item);
                written++;

                if (written % (target / 10) == 0)
                    PrintMemory($"at {written}");
            }
            catch (OutOfMemoryException ex)
            {
                Console.WriteLine($">>> CAUGHT OutOfMemoryException at item {i}:");
                Console.WriteLine($">>>   {ex.Message}");
                PrintMemory("At OOM catch");
                Console.WriteLine($">>> VERDICT: OOM IS catchable inside WriteAsync");
                break;
            }
        }
    }
    catch (OutOfMemoryException ex)
    {
        Console.WriteLine($">>> OutOfMemoryException ESCAPED inner catch at item {written}:");
        Console.WriteLine($">>>   {ex.Message}");
        Console.WriteLine($">>> VERDICT: OOM WAS NOT catchable (escaped)");
    }

    PrintMemory("After");
    Console.WriteLine($"  wrote={written}/{target}  value-size={LargeValueStruct.Size / 1024}KB  limit=65535B");
}

// ============================================================
//  Experiment 2: Large reference type (byte[4KB]), Unbounded
// ============================================================
static void Experiment2()
{
    Console.WriteLine("| Large reference type (byte[4KB]), Unbounded channel");
    Console.WriteLine("| Only 8-byte reference is stored in channel; the byte[] is on the heap");
    Console.WriteLine("| Expected: OOM at 'new byte[]' outside the channel (catchable)");
    PrintMemory("Before");

    var channel = Channel.CreateUnbounded<byte[]>();
    int written = 0;
    int target = ScaleItems(4 * 1024);
    bool oomAtAlloc = false;
    bool oomAtWrite = false;

    try
    {
        for (int i = 0; i < target; i++)
        {
            try
            {
                byte[] data = new byte[4 * 1024];
                data[0] = (byte)(i % 256);
                data[^1] = (byte)(i % 256);
                channel.Writer.TryWrite(data);
                written++;

                if (written % (target / 10) == 0)
                    PrintMemory($"at {written}");
            }
            catch (OutOfMemoryException ex)
            {
                oomAtAlloc = true;
                Console.WriteLine($">>> CAUGHT OutOfMemoryException at item {i}:");
                Console.WriteLine($">>>   {ex.Message}");
                PrintMemory("At OOM catch");
                Console.WriteLine($">>> VERDICT: OOM at 'new byte[]' IS catchable");
                break;
            }
        }
    }
    catch (OutOfMemoryException ex)
    {
        Console.WriteLine($">>> OutOfMemoryException ESCAPED at item {written}:");
        Console.WriteLine($">>>   {ex.Message}");
    }

    PrintMemory("After");
    Console.WriteLine($"  wrote={written}/{target}  oom-at-alloc={oomAtAlloc}  oom-at-write={oomAtWrite}");
}

// ============================================================
//  Experiment 3: Small value type (int, 4 bytes), Unbounded
// ============================================================
static void Experiment3()
{
    Console.WriteLine("| Small value type (int, 4 bytes), Unbounded channel");
    Console.WriteLine("| Each int is stored inline (4 bytes) but many items needed");
    Console.WriteLine("| Expected: OOM from many ConcurrentQueue segment allocations");
    PrintMemory("Before");

    var channel = Channel.CreateUnbounded<int>();
    int written = 0;
    int target = ScaleItems(4);
    bool caught = false;

    try
    {
        for (int i = 0; i < target; i++)
        {
            try
            {
                channel.Writer.TryWrite(i);
                written++;

                if (written % 5_000_000 == 0)
                    PrintMemory($"at {written / 1_000_000}M");
            }
            catch (OutOfMemoryException ex)
            {
                caught = true;
                Console.WriteLine($">>> CAUGHT OutOfMemoryException at item {i}:");
                Console.WriteLine($">>>   {ex.Message}");
                PrintMemory("At OOM catch");
                Console.WriteLine($">>> VERDICT: OOM IS catchable");
                break;
            }
        }
    }
    catch (OutOfMemoryException ex)
    {
        Console.WriteLine($">>> OutOfMemoryException ESCAPED at item {written}:");
        Console.WriteLine($">>>   {ex.Message}");
        Console.WriteLine($">>> VERDICT: OOM was NOT catchable (escaped)");
    }

    PrintMemory("After");
    Console.WriteLine($"  wrote={written:N0}/{target:N0}  caught={caught}");
}

// ============================================================
//  Experiment 4: Bounded channel, large value type — no OOM
// ============================================================
static async Task Experiment4()
{
    Console.WriteLine("| Large value type (4KB), Bounded(16) channel, backpressure");
    Console.WriteLine("| Buffer capped at 16 * 4KB = 64KB max");
    Console.WriteLine("| Expected: NO OOM — bounded channel prevents unbounded growth");
    PrintMemory("Before");

    var channel = Channel.CreateBounded<LargeValueStruct>(new BoundedChannelOptions(16)
    {
        FullMode = BoundedChannelFullMode.Wait
    });

    int written = 0;
    int target = Math.Min(ScaleItems(LargeValueStruct.Size), 500);
    bool caughtOom = false;
    bool consumerDone = false;

    var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));

    var consumer = Task.Run(async () =>
    {
        try
        {
            await foreach (var item in channel.Reader.ReadAllAsync(cts.Token))
            {
                await Task.Delay(1); // simulates slow work
            }
            consumerDone = true;
        }
        catch (OperationCanceledException) { }
    });

    try
    {
        for (int i = 0; i < target; i++)
        {
            try
            {
                var item = new LargeValueStruct();
                item.Touch();
                await channel.Writer.WriteAsync(item, cts.Token);
                written++;
                if (written % 50 == 0)
                    PrintMemory($"at {written}");
            }
            catch (OutOfMemoryException ex)
            {
                caughtOom = true;
                Console.WriteLine($">>> CAUGHT OutOfMemoryException at item {i}:");
                Console.WriteLine($">>>   {ex.Message}");
                break;
            }
        }
    }
    catch (OutOfMemoryException ex)
    {
        caughtOom = true;
        Console.WriteLine($">>> OutOfMemoryException: {ex.Message}");
    }
    finally
    {
        channel.Writer.Complete();
        try { await consumer; } catch { }
    }

    PrintMemory("After");
    Console.WriteLine($"  wrote={written}/{target}  consumerDone={consumerDone}  oom={caughtOom}");
    Console.WriteLine($"  VERDICT: {(caughtOom ? "OOM caught (unexpected)" : "NO OOM - bounded channel succeeded")}");
}
