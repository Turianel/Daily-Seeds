using System;
using System.IO;
using DailySeeds.Core;
using DailySeeds.Determinism;

namespace DailySeeds.Run
{
    /// <summary>
    /// Records one layer's generation: a tile hash after every stage, and the layer fingerprint taken right
    /// after WorldPlaceEntities, in the same frame as entity placement: before loot rolled in Start(), the mini
    /// barrels of FinishWorldGeneration and the simulation (liquids, physics, AI). Other mods may wrap
    /// WorldPlaceEntities and FinishWorldGeneration under other names (QoL Unknown does), so the call of
    /// DistributeMiniBarrels (StageSeeder) catches the same moment; the end of generation is only the last resort.
    /// </summary>
    internal sealed class LayerObserver : IGenerationObserver
    {
        private const string EntitiesStage = "WorldPlaceEntities";
        private const string FinishStage = "FinishWorldGeneration";
        private const string MiniBarrelsCall = "DistributeMiniBarrels";

        private readonly WorldGeneration _world;
        private readonly LayerEntry _entry;
        private bool _captured;

        public LayerObserver(WorldGeneration world, ulong layerSeed)
        {
            _world = world;
            _entry = new LayerEntry
            {
                BiomeDepth = world.biomeDepth,
                TotalTraveled = world.totalTraveled,
                EndlessLoops = world.endlessLoops,
                LayerSeed = SeedMath.ToHex(layerSeed),
                ArrivedByPod = world.doPod
            };
        }

        public void OnStageStarting(string stage)
        {
            if (!_captured && (stage == FinishStage || stage == MiniBarrelsCall)) Capture();
        }

        public void OnStageCompleted(string stage)
        {
            string hash = WorldFingerprint.HashBlocks(_world);
            _entry.Stages.Add(stage + ":" + hash);
            DebugLog.Verbose($"  stage {stage,-28} blocks={hash}");
            if (!_captured && stage == EntitiesStage) Capture();
        }

        public void OnCompleted()
        {
            if (!RunContext.Active) return;
            if (!_captured)
            {
                DebugLog.Warn("WorldPlaceEntities / FinishWorldGeneration were not seen; fingerprint taken at the end of generation.");
                Capture();
            }

            RunRecord r = RunContext.Current;
            _entry.GameTime = RunClock.GameSeconds;
            _entry.RealTime = RunClock.RealSeconds;
            _entry.Vitals = r.Vitals.Copy();
            r.Layers.Add(_entry);

            DebugLog.Info($"[Fingerprint] {r.PeriodId}/{r.Difficulty} layer={_entry.BiomeDepth} seed={_entry.LayerSeed} " +
                          $"blocks={_entry.BlocksHash} entities={_entry.EntitiesHash} names={_entry.EntityNamesHash} ({_entry.EntityCount}) fluid={_entry.FluidHash}");

            if (r.ServerRunId != null)
            {
                Net.ServerClient.Enqueue("layer", r, $"/v1/runs/{r.ServerRunId}/layer", new
                {
                    token = r.ServerToken,
                    idx = r.Layers.Count - 1,
                    biomeDepth = _entry.BiomeDepth,
                    totalTraveled = _entry.TotalTraveled,
                    endlessLoops = _entry.EndlessLoops,
                    layerSeed = _entry.LayerSeed,
                    blocks = _entry.BlocksHash,
                    entities = _entry.EntitiesHash,
                    entityNames = _entry.EntityNamesHash,
                    fluid = _entry.FluidHash,
                    gameTime = _entry.GameTime,
                    realTime = _entry.RealTime,
                    vitals = _entry.Vitals,
                    arrivedByPod = _entry.ArrivedByPod,
                    maxDepth = r.MaxDescentDepthMeters
                });
            }

            if (r.StartLoadout == null)
            {
                r.StartLoadout = LoadoutSnapshot.Capture();
                DebugLog.Verbose($"Start loadout: {r.StartLoadout?.Items.Count ?? 0} item(s)");
            }
        }

        private void Capture()
        {
            _captured = true;
            _entry.BlocksHash = WorldFingerprint.HashBlocks(_world);
            _entry.FluidHash = WorldFingerprint.HashFluid();
            WorldFingerprint.HashEntities(out _entry.EntitiesHash, out _entry.EntityNamesHash, out _entry.EntityCount);

            if (!Plugin.DumpEntities.Value || !RunContext.Active) return;
            try
            {
                var keys = WorldFingerprint.CollectEntityKeys();
                keys.Sort(StringComparer.Ordinal);
                Directory.CreateDirectory(RunStorage.RootDir);
                string file = Path.Combine(RunStorage.RootDir,
                    $"entities_{RunContext.Current.PeriodId}_{RunContext.Current.Difficulty}_L{_entry.BiomeDepth}_{DateTime.UtcNow:HHmmss}.txt");
                File.WriteAllLines(file, keys);
                DebugLog.Verbose("Entity list written to " + file);
            }
            catch (Exception ex)
            {
                DebugLog.Warn("Could not write entity list: " + ex.Message);
            }
        }
    }
}
