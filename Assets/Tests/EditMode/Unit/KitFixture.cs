using System;
using System.Reflection;
using System.Runtime.ExceptionServices;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

namespace EllenQA.Unit
{
    // Gamekit2D lives in Assembly-CSharp. Keep its scripts and assembly layout unchanged.
    public abstract class KitFixture
    {
        GameObject root;

        [SetUp]
        public void CreateFixture()
        {
            root = new GameObject("Ellen QA unit fixture") { hideFlags = HideFlags.HideAndDontSave };
            root.SetActive(false); // Avoid OnEnable registering with the live save manager.
        }

        [TearDown]
        public void ReleaseFixture()
        {
            if (root) UnityEngine.Object.DestroyImmediate(root);
        }

        protected Component Add(string name) =>
            root.AddComponent(Type.GetType("Gamekit2D." + name + ", Assembly-CSharp", true));

        protected static FieldInfo Field(object target, string name) =>
            target.GetType().GetField(name) ?? throw new MissingFieldException(target.GetType().Name, name);

        protected static object Call(Component target, string name, params object[] arguments)
        {
            var method = target.GetType().GetMethod(name) ?? throw new MissingMethodException(target.GetType().Name, name);
            try { return method.Invoke(target, arguments); }
            catch (TargetInvocationException error) when (error.InnerException != null)
            {
                ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }

        protected static void Check<T>(string observation, T expected, T actual)
        {
            Debug.Log($"ELLEN_QA CHECK {observation} expected={expected} actual={actual}");
            Assert.AreEqual(expected, actual, observation);
        }

        // Bind a real UnityAction<Damager, Damageable> without referencing the game assembly.
        protected static void InitEvent(Component target, string name, Action<object, object> listener = null)
        {
            var field = Field(target, name);
            var evt = (UnityEventBase)Activator.CreateInstance(field.FieldType);
            field.SetValue(target, evt);
            if (listener == null) return;
            var add = field.FieldType.GetMethod("AddListener");
            var actionType = add.GetParameters()[0].ParameterType;
            var action = Delegate.CreateDelegate(actionType, listener.Target, listener.Method);
            add.Invoke(evt, new object[] { action });
        }
    }
}
