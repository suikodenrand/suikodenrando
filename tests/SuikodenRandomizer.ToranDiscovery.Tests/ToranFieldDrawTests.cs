using System;
using System.Linq;
using Il2CppInterop.Runtime;
using SuikodenRandomizer.AvatarPlugin;
using UnityEngine.AddressableAssets;

internal static class ToranFieldDrawTests
{
    internal static void Run()
    {
        CheckMapAccess();
        CheckFieldRelease();
        ToranMinimapTextureTests.Run();
        var hull = new AnimeSPRITE();
        ToranDiscoveryFieldDraw.Draw(hull);
        if (Il2CppClassPointerStore.RequestedType != typeof(AnimeSpriteManager) || !IL2CPP.CheckedToken)
            throw new InvalidOperationException("The parked hull selected the wrong native draw method.");
        if (IL2CPP.Actor != hull.Pointer || IL2CPP.Priority != 1 || IL2CPP.Offset is not { Length: 8 } offset ||
            !offset.AsSpan().SequenceEqual(new byte[8]))
            throw new InvalidOperationException("The field draw lost its actor, priority, or empty nullable float value.");

        IL2CPP.NextException = 0x14000;
        try
        {
            ToranDiscoveryFieldDraw.Draw(hull);
            throw new InvalidOperationException("The field draw lost a native exception.");
        }
        catch (Il2CppException error) when (error.NativeException == IL2CPP.NextException) { }
        finally { IL2CPP.NextException = IntPtr.Zero; }
    }

    private static void CheckFieldRelease()
    {
        var previous = (ToranCampaign.Current, Addressables.m_AddressablesInstance);
        try
        {
            var image = new UnityEngine.UI.Image { sprite = new(), overrideSprite = new() };
            var field = new Fmain_c { smap = image };
            var original = image.sprite;
            var flight = image.overrideSprite;
            var walker = field.f_work.a_data_hd = new FieldAsset();
            ToranCampaign.Current = new() { OpenWorld = true };
            Addressables.m_AddressablesInstance = null;
            ToranDiscoveryFieldMap.BeforeFieldExit(field);
            if (image.sprite != original || field.f_work.a_data_hd != walker)
                throw new InvalidOperationException("Missing ownership data must leave field teardown to the game.");

            var registry = Addressables.m_AddressablesInstance = new();
            ToranCampaign.Current.OpenWorld = false;
            ToranDiscoveryFieldMap.BeforeFieldExit(field);
            if (image.sprite != original || field.f_work.a_data_hd != walker)
                throw new InvalidOperationException("The Open World guard changed story field teardown.");

            ToranCampaign.Current.OpenWorld = true;
            registry.m_resultToHandle[walker] = 1;
            ToranDiscoveryFieldMap.BeforeFieldExit(field);
            if (field.smap != image || image.sprite != null || image.overrideSprite != flight ||
                field.f_work.a_data_hd != walker || !registry.m_resultToHandle.Remove(walker))
                throw new InvalidOperationException("Field teardown mixed the original map, flight override or tracked walker.");

            image.sprite = original;
            registry.m_resultToHandle[original] = 2;
            ToranDiscoveryFieldMap.BeforeFieldExit(field);
            ToranDiscoveryFieldMap.BeforeFieldExit(field);
            if (image.sprite != original || image.overrideSprite != flight || field.f_work.a_data_hd != null ||
                !registry.m_resultToHandle.Remove(original))
                throw new InvalidOperationException("The native minimap lost its lease while discarding untracked walking data.");
        }
        finally { (ToranCampaign.Current, Addressables.m_AddressablesInstance) = previous; }
    }

    private static void CheckMapAccess()
    {
        var previous = (ToranCampaign.Current, OldSrcBase.game_work);
        try
        {
            OldSrcBase.game_work = new GAME_WORK();
            var party = OldSrcBase.game_work.party_data;
            party.party_item = new([176, 6, 2]);
            party.party_item_kazu = 3;
            bool CanDisplay()
            {
                bool result = Fmain_c.smap_chk();
                ToranDiscoveryFieldMap.Postfix(ref result);
                return result;
            }

            ToranCampaign.Current = new() { OpenWorld = true };
            if (!CanDisplay()) throw new InvalidOperationException("New Open World campaign lacks the overworld map.");
            ToranCampaign.Current = new() { OpenWorld = true, AwaitingStart = false, HasAirship = true };
            if (!CanDisplay() || party.party_item_kazu != 3 || !party.party_item.SequenceEqual(new byte[] { 176, 6, 2 }))
                throw new InvalidOperationException("Restoring the map changed the existing party inventory.");

            ToranCampaign.Current = new() { OpenWorld = false };
            if (CanDisplay()) throw new InvalidOperationException("Non-Open World campaign unlocked the map early.");
            ToranCampaign.Current = null;
            if (CanDisplay()) throw new InvalidOperationException("The map unlock persisted after leaving Open World.");
            party.party_item[1] = 0x52;
            if (!CanDisplay()) throw new InvalidOperationException("A native Suiko Map stopped working.");
        }
        finally { (ToranCampaign.Current, OldSrcBase.game_work) = previous; }
    }
}
