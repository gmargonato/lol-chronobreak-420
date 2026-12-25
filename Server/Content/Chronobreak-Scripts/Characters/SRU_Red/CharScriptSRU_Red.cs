namespace CharScripts;

public class CharScriptSRU_Red : CharScript
{
    public override void OnActivate()
    {
        if (owner == null)
        {
            return;
        }

        OldAPI.AddBuff("BlessingoftheLizardElder", 25000f, 1, null, owner, owner);
    }
}
