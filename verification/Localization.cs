using System.IO;
using MofuRun;
using NUnit.Framework;
using Unilacrum;
using UnityEngine;

namespace UnitTests.LocalizationFallback;

[SetUpFixture]
public sealed class LocalizationAssets
{
    SceneBinding binding;
    [OneTimeSetUp]
    public void Start()
    {
        var document=new SceneDocument();
        document.CreateGameObject("Test");
        binding=new SceneBinding(document);
        binding.Enter();
        foreach(var path in Directory.EnumerateFiles(Path.Combine(Fixtures.Root,"ndmf/UnitTests~/LocalizationFallback"),"*.po"))
            binding.assetFactories["Packages/nadena.dev.ndmf/UnitTests/LocalizationFallback/"+Path.GetFileName(path)]=()=>
            {
                using var file=File.OpenRead(path);
                return new LocalizationAsset(file);
            };
    }

    [OneTimeTearDown]
    public void Finish()=>binding?.Exit();
}
