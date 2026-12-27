using nadena.dev.ndmf;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEditor.SceneManagement;

namespace UnitTests;

public class SceneManagementTests:TestBase
{
    [Test]
    public void SameNameRootAndDetachedChildKeepTheirScene()
    {
        var editor=SceneManager.GetActiveScene();
        var avatar=new GameObject("Twin");
        var other=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
        var twin=new GameObject("Twin");
        SceneManager.MoveGameObjectToScene(twin,other);
        var nested=new GameObject("Nested");
        nested.transform.SetParent(twin.transform,false);
        Assert.AreEqual(other,nested.scene);
        var report=ErrorReport.Create(twin,false);
        try
        {
            Assert.AreEqual(2,SceneManager.sceneCount);
            Assert.AreEqual(editor,avatar.scene);
            Assert.IsTrue(report.TryResolveAvatar(out var found));
            Assert.AreSame(twin,found);
            nested.transform.SetParent(null,false);
            CollectionAssert.AreEquivalent(new[]{twin,nested},other.GetRootGameObjects());
            EditorSceneManager.CloseScene(other,true);
            Assert.IsTrue(nested==null);
            Assert.IsFalse(report.TryResolveAvatar(out _));
            Assert.AreEqual(editor,avatar.scene);
        }
        finally {ErrorReport.Clear();}
    }
}
