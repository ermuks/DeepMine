using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace DeepMine
{
    /// <summary>
    /// Light2D registers itself with the 2D renderer in OnEnable using its current type, so runtime lights must be
    /// configured on an inactive GameObject and activated afterwards.
    /// </summary>
    public static class LightUtil
    {
        public static Light2D Create(string name, Transform parent, Light2D.LightType type)
        {
            GameObject go = new GameObject(name);
            go.SetActive(false);
            go.transform.SetParent(parent, false);
            Light2D l = go.AddComponent<Light2D>();
            l.lightType = type;
            return l;
        }

        public static Light2D Point(string name, Transform parent, float radius, float intensity, Color color)
        {
            Light2D l = Create(name, parent, Light2D.LightType.Point);
            l.pointLightInnerRadius = Mathf.Min(0.3f, radius * 0.1f);
            l.pointLightOuterRadius = radius;
            l.intensity = intensity;
            l.color = color;
            l.falloffIntensity = 0.6f;
            l.gameObject.SetActive(true);
            return l;
        }
    }
}
