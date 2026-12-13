using System.Collections.Generic;

public sealed class DOUGUCON
{
    public sbyte typ, miseno, dkaz, hkaz;
    public SHOP_DOUGU ddat = new();
    public List<SP_DHDAT> dodat = new(), hdat = new();
}
public sealed class SP_DHDAT { public sbyte sno, dhno, kosuu, mno; }
public class SD_SINA { public byte sno, dno; }
public sealed class SD_HORI : SD_SINA { }
public sealed class SHOP_DOUGU { public List<SD_SINA> doug = new(); public List<SD_HORI> hori = new(); }
#pragma warning disable CS8981 // Native interop name.
public sealed class dougu
{
    public DOUGUCON ShopDouguInit() => new();
    public void SDHoridashiCheck(DOUGUCON shop) { }
    public static void SDUriOpen(DOUGUCON shop) { }
    public static void SDUriOk(DOUGUCON shop) { }
    public static void SDUriCom(DOUGUCON shop) { }
}
#pragma warning restore CS8981
public static class G2_SYS { public static uint G2_item_value(object data, int type, int id) => 100; }
