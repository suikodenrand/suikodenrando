public sealed class PLAYER_FIELD { public OPD_DATA? opd_data; }
public sealed class PLAYER_DATA : NativeObject { public PLAYER_FIELD? field_data; }
public sealed class VILLAGE_WORK { public OPD_DATA? dash_opd; }
public sealed class Village_c : NativeObject
{
    public VILLAGE_WORK? v_work;
    public NativeObject? player = new(), player_normal = new(), player_dash = new();
    public void InitPlayerSprite() { }
    public void DeletePlayerSprite() { }
    public void Create2DAnimeHuman(OPD_DATA data, int direction) { }
}
