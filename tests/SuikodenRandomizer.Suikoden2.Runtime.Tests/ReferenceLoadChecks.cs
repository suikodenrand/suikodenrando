using System;
using System.IO;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SuikodenRandomizer.Suikoden2Plugin;

internal static partial class Program
{
    private static GAME_WORK LoadFixture()
    {
        var game = Fixture(1, 80);
        var data = game.chara_data;
        var fixedRows = new Il2CppReferenceArray<C_KOTEI_DAT>(85);
        var variableRows = new Il2CppReferenceArray<C_VARIA_DAT>(85);
        var arms = new Il2CppReferenceArray<ARMS_DATA>(84);
        for (int i = 0; i < 85; i++)
        {
            fixedRows[i] = data.c_kotei_dat[i];
            variableRows[i] = data.c_varia_dat[i];
            if (i < arms.Count) arms[i] = game.arms_data[i];
        }
        data.c_kotei_dat = fixedRows;
        data.c_varia_dat = variableRows;
        game.arms_data = arms;
        return game;
    }

    private static void ReferenceLoadChecks()
    {
        const string snapshot = "sod030-private-synthetic-load";
        Gsd2Plugin.Seed = "f9f93352a2";
        Gsd2Plugin.Mode = "Shuffle";
        Gsd2Plugin.IncludeProtagonist = false;
        Gsd2Plugin.StartPoint = "Opening";
        var original = LoadFixture();
        OldSrcBase.game_work = original;
        var runtime = new Gsd2Runtime();
        Gsd2Runtime.Current = runtime;
        runtime.BeginNewGame();
        runtime.ObserveNativeDataset();
        runtime.CompleteNativeNewGame();
        runtime.BeginSave();
        Check(runtime.BindSnapshot(snapshot), "Could not bind reference fixture");
        var saved = Gsd2NativeData.Characters(original.chara_data);
        runtime.EndSave();
        byte[] binding = File.ReadAllBytes(BindingFile(snapshot));
        string variables = Variables(saved);
        string expected = Statics(original.chara_data) + Arms(original);
        var rows = saved.c_varia_dat;
        Check(rows.BarrierWrites == 85 && saved.c_kotei_dat.BarrierWrites == 85,
            "A detached table bypassed the collector");
        Reject<ArgumentOutOfRangeException>(() => Gsd2NativeData.Store(rows, -1, rows[19]));
        Reject<ArgumentOutOfRangeException>(() => Gsd2NativeData.Store(rows, 85, rows[19]));
        Reject<InvalidOperationException>(() => Gsd2NativeData.Store(rows, 19, null!));
        Reject<InvalidOperationException>(() => Gsd2NativeData.Store(original.ovit_data.bogu_data, 0, original.ovit_data.bogu_data[0]));
        Check(rows.BarrierWrites == 85, "Rejected writes changed the table");
        for (int i = 0; i < 30; i++)
        {
            var game = LoadFixture();
            OldSrcBase.game_work = game;
            if (i < 10) runtime = new Gsd2Runtime();
            Gsd2Runtime.Current = runtime;
            runtime.PrepareLoad(snapshot);
            game.chara_data = Gsd2NativeData.Characters(saved);
            runtime.CompleteLoad(true);
            var data = game.chara_data;
            Check(data.c_kotei_dat.BarrierWrites > 85 && data.c_varia_dat.BarrierWrites == 85 &&
                game.arms_data.BarrierWrites > 84 && data.c_varia_dat.All(row => row.item_eqp.BarrierWrites == 3),
                "A load or publication bypassed the collector");
            Check(!ReferenceEquals(data.c_varia_dat[19], rows[19]) && !ReferenceEquals(data.c_kotei_dat[19], saved.c_kotei_dat[19]) &&
                !ReferenceEquals(data.c_varia_dat[19].item_eqp[0], rows[19].item_eqp[0]), "Aliased native row 19");
            Check(variables == Variables(data) && expected == Statics(data) + Arms(game), "Saved or projected data drifted on load " + i);
            Check(File.ReadAllBytes(BindingFile(snapshot)).SequenceEqual(binding), "Loading altered the stored binding");
        }
    }
}
