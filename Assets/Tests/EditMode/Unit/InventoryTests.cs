using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Events;

namespace EllenQA.Unit
{
    public sealed class InventoryTests : KitFixture
    {
        static readonly string[] Items = { "Staff", "Gun", "Key1", "Key2", "Key3" };
        Component inventory;
        int added, removed;

        [SetUp]
        public void PrepareInventory()
        {
            inventory = Add("InventoryController");
            added = removed = 0;
            var field = Field(inventory, "inventoryEvents");
            var type = field.FieldType.GetElementType();
            var events = Array.CreateInstance(type, Items.Length);
            for (int i = 0; i < Items.Length; i++)
            {
                var entry = Activator.CreateInstance(type);
                var onAdd = new UnityEvent();
                var onRemove = new UnityEvent();
                if (Items[i] == "Key1")
                {
                    onAdd.AddListener(() => added++);
                    onRemove.AddListener(() => removed++);
                }
                Field(entry, "key").SetValue(entry, Items[i]);
                Field(entry, "OnAdd").SetValue(entry, onAdd);
                Field(entry, "OnRemove").SetValue(entry, onRemove);
                events.SetValue(entry, i);
            }
            field.SetValue(inventory, events);
            Assert.IsFalse(Items.Any(Has), "SETUP expected an empty inventory");
        }

        bool Has(string key) => (bool)Call(inventory, "HasItem", key);
        void Give(string key) => Call(inventory, "AddItem", key);

        [Test]
        public void UT01_AddKey()
        {
            Give("Key1");
            Check("HasItem.Key1", true, Has("Key1"));
            Check("Key1.OnAdd", 1, added);
        }

        [Test]
        public void UT02_DuplicateKeyFiresOnce()
        {
            Give("Key1");
            Give("Key1");
            Check("HasItem.Key1", true, Has("Key1"));
            Check("Key1.OnAdd", 1, added);
        }

        [Test]
        public void UT03_RemoveOnlySelectedKey()
        {
            Give("Key1");
            Give("Key2");
            Assert.IsTrue(Has("Key1") && Has("Key2"), "SETUP both keys required");
            Call(inventory, "RemoveItem", "Key1");
            Check("HasItem.Key1", false, Has("Key1"));
            Check("HasItem.Key2", true, Has("Key2"));
            Check("Key1.OnRemove", 1, removed);
        }

        [Test]
        public void UT04_RemoveAbsentKeyIsSafe()
        {
            Assert.DoesNotThrow(() => Call(inventory, "RemoveItem", "Key1"));
            Check("HasItem.Key1", false, Has("Key1"));
            Check("Key1.OnRemove", 0, removed);
        }

        [Test]
        public void UT05_ClearAllItems()
        {
            foreach (var item in Items) Give(item);
            Assert.IsTrue(Items.All(Has), "SETUP all items required");
            Call(inventory, "Clear");
            foreach (var item in Items) Check("HasItem." + item, false, Has(item));
        }
    }
}
