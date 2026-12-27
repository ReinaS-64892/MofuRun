using MofuRun;
using NUnit.Framework;
using Unilacrum;

namespace nadena.dev.modular_avatar.test.ArmatureAwase;

[SetUpFixture]
public class ArmatureScene
{
    SceneBinding binding;

    [OneTimeSetUp]
    public void Begin()
    {
        var document=new SceneDocument();
        document.CreateGameObject("Avatar");
        binding=new SceneBinding(document);
        binding.Enter();
    }

    [OneTimeTearDown]
    public void End()=>binding.Exit();
}
