namespace CharScripts;

public class CharScriptSRU_Blue : CharScript
{
    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        OldAPI.AddBuff("CrestoftheAncientGolem", 25000f, 1, null, owner, owner);
    }
}
