using System.Collections.Generic;
using NUnit.Framework;
using Yujian.Prototype;
using Yujian.Save;

namespace Yujian.Tests
{
    /// <summary>
    /// 出海永久强化（方案 B，v5）的存档适配：
    /// BoatGrowthSaveParticipant 的 Capture / Restore、SaveData.Normalize、旧版本缺字段与序列化往返。
    /// </summary>
    public class BoatGrowthSaveTests : WhiteBoxTestBase
    {
        [SetUp]
        public void ResetGrowthState()
        {
            PrototypeGrowthFlow.ResetForTests();
        }

        [TearDown]
        public void CleanUpGrowthState()
        {
            PrototypeGrowthFlow.ResetForTests();
        }

        private BoatGrowthSaveParticipant MakeParticipant()
        {
            return AddComponent<BoatGrowthSaveParticipant>(NewGameObject("BoatGrowthParticipant"));
        }

        [Test]
        public void Capture_WritesSortedSnapshotIntoNewBoatGrowthSave()
        {
            Assert.That(BoatGrowth.AddLevel(
                PrototypeGrowthCatalog.BoatSpeedId, PrototypeGrowthCatalog.DefaultMaxStacks), Is.True);
            Assert.That(BoatGrowth.AddLevel(
                PrototypeGrowthCatalog.HookHoldTimeId, PrototypeGrowthCatalog.DefaultMaxStacks), Is.True);
            Assert.That(BoatGrowth.AddLevel(
                PrototypeGrowthCatalog.HookHoldTimeId, PrototypeGrowthCatalog.DefaultMaxStacks), Is.True);

            List<BoatGrowthEntry> expected = BoatGrowth.Snapshot();
            BoatGrowthSaveParticipant participant = MakeParticipant();
            SaveData data = NewValidSaveData();
            data.boatGrowth = null;

            participant.Capture(data);

            Assert.That(data.boatGrowth, Is.Not.Null, "Capture 应补出 BoatGrowthSave");
            Assert.That(data.boatGrowth.entries, Is.Not.Null);
            Assert.That(data.boatGrowth.entries.Count, Is.EqualTo(2));
            Assert.That(expected.Count, Is.EqualTo(2));

            for (int i = 0; i < expected.Count; i++)
            {
                Assert.That(data.boatGrowth.entries[i].id, Is.EqualTo(expected[i].id));
                Assert.That(data.boatGrowth.entries[i].level, Is.EqualTo(expected[i].level));
            }

            Assert.That(data.boatGrowth.entries[0].id,
                Is.EqualTo(PrototypeGrowthCatalog.BoatSpeedId));
            Assert.That(data.boatGrowth.entries[0].level, Is.EqualTo(1));
            Assert.That(data.boatGrowth.entries[1].id,
                Is.EqualTo(PrototypeGrowthCatalog.HookHoldTimeId));
            Assert.That(data.boatGrowth.entries[1].level, Is.EqualTo(2));
        }

        [Test]
        public void Capture_NullData_DoesNothing()
        {
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.BoatSpeedId, 3), Is.True);
            BoatGrowthSaveParticipant participant = MakeParticipant();

            Assert.DoesNotThrow(() => participant.Capture(null));
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1));
        }

        [Test]
        public void Restore_ReplacesExistingAndHandlesDuplicatesAndInvalidEntries()
        {
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.BoatTurnId, 3), Is.True);

            BoatGrowthSaveParticipant participant = MakeParticipant();
            SaveData data = NewValidSaveData();
            data.boatGrowth = new BoatGrowthSave
            {
                entries = new List<BoatGrowthEntry>
                {
                    null,
                    new BoatGrowthEntry { id = null, level = 2 },
                    new BoatGrowthEntry { id = string.Empty, level = 2 },
                    new BoatGrowthEntry { id = PrototypeGrowthCatalog.HookHoldTimeId, level = 0 },
                    new BoatGrowthEntry { id = PrototypeGrowthCatalog.NetRadiusId, level = -3 },
                    new BoatGrowthEntry { id = PrototypeGrowthCatalog.BoatSpeedId, level = 2 },
                    new BoatGrowthEntry { id = PrototypeGrowthCatalog.BoatSpeedId, level = 5 },
                    new BoatGrowthEntry { id = PrototypeGrowthCatalog.BoatSpeedId, level = 1 },
                    new BoatGrowthEntry { id = PrototypeGrowthCatalog.NetRadiusId, level = 3 },
                },
            };

            participant.Restore(data);

            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatTurnId), Is.EqualTo(0),
                "Restore 应先清掉旧数据");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.HookHoldTimeId), Is.EqualTo(0),
                "level <= 0 应跳过");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId),
                Is.EqualTo(PrototypeGrowthCatalog.DefaultMaxStacks),
                "重复 ID 取最大层数后夹到目录上限（level 5 → 3）");
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.NetRadiusId), Is.EqualTo(3));
            Assert.That(BoatGrowth.GetLevel(string.Empty), Is.EqualTo(0));
            Assert.That(BoatGrowth.Snapshot().Count, Is.EqualTo(2),
                "空 ID / 非正层数的条目不应进入状态");
        }

        [Test]
        public void Restore_NullBoatGrowth_ClearsExistingWithoutThrowing()
        {
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.BoatSpeedId, 3), Is.True);

            BoatGrowthSaveParticipant participant = MakeParticipant();
            SaveData data = NewValidSaveData();
            data.boatGrowth = null;

            Assert.DoesNotThrow(() => participant.Restore(data));
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(0));
            Assert.That(BoatGrowth.Snapshot(), Is.Empty);
        }

        [Test]
        public void Restore_NullData_DoesNothing()
        {
            Assert.That(BoatGrowth.AddLevel(PrototypeGrowthCatalog.BoatSpeedId, 3), Is.True);

            BoatGrowthSaveParticipant participant = MakeParticipant();

            Assert.DoesNotThrow(() => participant.Restore(null));
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.BoatSpeedId), Is.EqualTo(1));
        }

        [Test]
        public void Normalize_NullBoatGrowth_FillsObjectAndEntries()
        {
            SaveData data = new SaveData();
            data.boatGrowth = null;

            data.Normalize();

            Assert.That(data.boatGrowth, Is.Not.Null);
            Assert.That(data.boatGrowth.entries, Is.Not.Null);
            Assert.That(data.boatGrowth.entries, Is.Empty);
        }

        [Test]
        public void Normalize_NullBoatGrowthEntries_FillsEmptyListAndKeepsExisting()
        {
            SaveData data = new SaveData();
            data.boatGrowth = new BoatGrowthSave { entries = null };

            data.Normalize();

            Assert.That(data.boatGrowth.entries, Is.Not.Null);
            Assert.That(data.boatGrowth.entries, Is.Empty);

            data.boatGrowth.entries.Add(new BoatGrowthEntry
            {
                id = PrototypeGrowthCatalog.BoatSpeedId,
                level = 2,
            });
            data.Normalize();

            Assert.That(data.boatGrowth.entries.Count, Is.EqualTo(1));
            Assert.That(data.boatGrowth.entries[0].id,
                Is.EqualTo(PrototypeGrowthCatalog.BoatSpeedId));
            Assert.That(data.boatGrowth.entries[0].level, Is.EqualTo(2));
        }

        [Test]
        public void OldVersion4Json_WithoutBoatGrowth_DeserializesToEmptyBoatGrowth()
        {
            const string legacyJson =
                "{\"version\":4,\"savedAtUtc\":637000000000000000,\"currency\":12}";

            JsonSaveSerializer serializer = new JsonSaveSerializer();
            SaveData data = serializer.Deserialize(legacyJson);

            Assert.That(data, Is.Not.Null);
            Assert.That(data.version, Is.EqualTo(4));
            Assert.That(data.savedAtUtc, Is.EqualTo(637000000000000000L));
            Assert.That(data.currency, Is.EqualTo(12));
            Assert.That(data.boatGrowth, Is.Not.Null, "旧存档缺少 boatGrowth 时应补成空对象");
            Assert.That(data.boatGrowth.entries, Is.Not.Null);
            Assert.That(data.boatGrowth.entries.Count, Is.EqualTo(0));
        }

        [Test]
        public void OldVersion4Json_ThroughSaveSystem_ParsesAsCurrentVersionWithEmptyBoatGrowth()
        {
            SaveSystem saveSystem = AddComponent<SaveSystem>(NewGameObject("SaveSystem"));
            JsonSaveSerializer serializer = new JsonSaveSerializer();
            TestReflect.Set(saveSystem, "serializer", serializer);

            const string legacyJson =
                "{\"version\":4,\"savedAtUtc\":637000000000000000,\"currency\":12}";

            object[] arguments = { legacyJson, null, null, 0 };
            bool result = (bool)TestReflect.Invoke(saveSystem, "TryParseSaveData", arguments);

            SaveData parsed = (SaveData)arguments[1];
            string error = (string)arguments[2];
            int fileVersion = (int)arguments[3];

            Assert.That(result, Is.True, error);
            Assert.That(fileVersion, Is.EqualTo(4));
            Assert.That(parsed.version, Is.EqualTo(SaveData.CurrentVersion));
            Assert.That(SaveData.CurrentVersion, Is.EqualTo(6));
            Assert.That(parsed.currency, Is.EqualTo(12));
            Assert.That(parsed.boatGrowth, Is.Not.Null);
            Assert.That(parsed.boatGrowth.entries, Is.Not.Null);
            Assert.That(parsed.boatGrowth.entries, Is.Empty);
            Assert.That(parsed.boatCapacityLevel, Is.EqualTo(1), "旧存档没有船只等级 → 1 级");
        }

        [Test]
        public void Roundtrip_CurrentVersion_PreservesBoatGrowthEntries()
        {
            SaveData original = NewValidSaveData();
            original.boatGrowth.entries.Add(new BoatGrowthEntry
            {
                id = PrototypeGrowthCatalog.HookHoldTimeId,
                level = 3,
            });
            original.boatGrowth.entries.Add(new BoatGrowthEntry
            {
                id = PrototypeGrowthCatalog.BoatSpeedId,
                level = 1,
            });

            JsonSaveSerializer serializer = new JsonSaveSerializer();
            SaveData restored = serializer.Deserialize(serializer.Serialize(original));

            Assert.That(restored, Is.Not.Null);
            Assert.That(restored.version, Is.EqualTo(SaveData.CurrentVersion));
            Assert.That(restored.boatGrowth, Is.Not.Null);
            Assert.That(restored.boatGrowth.entries, Is.Not.Null);
            Assert.That(restored.boatGrowth.entries.Count, Is.EqualTo(2));
            Assert.That(restored.boatGrowth.entries[0].id,
                Is.EqualTo(PrototypeGrowthCatalog.HookHoldTimeId));
            Assert.That(restored.boatGrowth.entries[0].level, Is.EqualTo(3));
            Assert.That(restored.boatGrowth.entries[1].id,
                Is.EqualTo(PrototypeGrowthCatalog.BoatSpeedId));
            Assert.That(restored.boatGrowth.entries[1].level, Is.EqualTo(1));
        }

        [Test]
        public void CaptureSerializeDeserializeRestore_RestoresPermanentLevels()
        {
            BoatGrowthSaveParticipant participant = MakeParticipant();
            Assert.That(BoatGrowth.AddLevel(
                PrototypeGrowthCatalog.HookHoldTimeId, PrototypeGrowthCatalog.DefaultMaxStacks), Is.True);
            Assert.That(BoatGrowth.AddLevel(
                PrototypeGrowthCatalog.HookHoldTimeId, PrototypeGrowthCatalog.DefaultMaxStacks), Is.True);
            Assert.That(BoatGrowth.AddLevel(
                PrototypeGrowthCatalog.NetRadiusId, PrototypeGrowthCatalog.DefaultMaxStacks), Is.True);

            SaveData saved = NewValidSaveData();
            participant.Capture(saved);

            JsonSaveSerializer serializer = new JsonSaveSerializer();
            SaveData loaded = serializer.Deserialize(serializer.Serialize(saved));

            BoatGrowth.Clear();
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.HookHoldTimeId), Is.EqualTo(0));

            participant.Restore(loaded);

            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.HookHoldTimeId), Is.EqualTo(2));
            Assert.That(BoatGrowth.GetLevel(PrototypeGrowthCatalog.NetRadiusId), Is.EqualTo(1));
        }
    }
}
