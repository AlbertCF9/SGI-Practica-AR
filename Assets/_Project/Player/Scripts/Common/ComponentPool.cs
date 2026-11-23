using System.Collections.Generic;
using UnityEngine;

namespace SGI.Player
{
    /// <summary>Pool sencillo de prefabs para no crear y destruir objetos en cada disparo.</summary>
    public class ComponentPool<T> where T : Component
    {
        readonly T m_Prefab;
        readonly Transform m_Parent;
        readonly Stack<T> m_Free = new Stack<T>();

        public ComponentPool(T prefab, Transform parent, int prewarm = 0)
        {
            m_Prefab = prefab;
            m_Parent = parent;
            for (int i = 0; i < prewarm; i++) Release(Create());
        }

        T Create()
        {
            var item = Object.Instantiate(m_Prefab, m_Parent);
            item.gameObject.SetActive(false);
            return item;
        }

        public T Get(Vector3 position, Quaternion rotation)
        {
            var item = m_Free.Count > 0 ? m_Free.Pop() : Create();
            item.transform.SetPositionAndRotation(position, rotation);
            item.gameObject.SetActive(true);
            return item;
        }

        public void Release(T item)
        {
            if (item == null) return;
            item.gameObject.SetActive(false);
            m_Free.Push(item);
        }
    }
}
