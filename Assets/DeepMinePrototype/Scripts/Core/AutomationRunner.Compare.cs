using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace DeepMine
{
    /// <summary>
    /// -dmCompare &lt;outDir&gt; -dmCompareA &lt;tourDirBefore&gt; -dmCompareB &lt;tourDirAfter&gt; [-dmCompareEvery 1] [-dmCompareOnlyShared 0]
    /// Puts two recordings of the -dmUiTour script side by side (before on the left, after on the right), one output
    /// frame per input frame, with the name of the part of the tour underneath, and writes them as JPG frames for
    /// Tools/InputCheck/frames_to_avi.js. The two tours are lined up part by part by the part's letter (tour.txt of each):
    /// the after tour has more parts, and a part that takes a few frames more in one of them does not put the rest out of
    /// step (the shorter side holds its last frame). Parts only the after tour has follow at the end, with an empty left side.
    /// </summary>
    public sealed partial class AutomationRunner
    {
        private struct TourPart
        {
            public int Start;
            public int End;
            public string Id;
            public string Name;
        }

        private static List<TourPart> ReadTourParts(string dir)
        {
            List<TourPart> parts = new List<TourPart>();
            string file = Path.Combine(dir, "tour.txt");
            if (!File.Exists(file))
            { return parts; }
            string[] lines = File.ReadAllLines(file);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                // "00164  5.47 s  B upgrades window": a part starts right after "s  "; strips are indented further.
                if (line.Length < 12 || !char.IsDigit(line[0]))
                { continue; }
                int s = line.IndexOf(" s  ", StringComparison.Ordinal);
                if (s < 0 || s + 5 > line.Length || line[s + 4] == ' ')
                { continue; }
                int frame;
                if (!int.TryParse(line.Substring(0, 5), NumberStyles.Integer, CultureInfo.InvariantCulture, out frame))
                { continue; }
                TourPart p = new TourPart();
                p.Start = frame;
                p.End = frame;
                p.Name = line.Substring(s + 4).Trim();
                int space = p.Name.IndexOf(' ');
                p.Id = space > 0 ? p.Name.Substring(0, space) : p.Name;
                if (parts.Count > 0)
                {
                    TourPart prev = parts[parts.Count - 1];
                    prev.End = frame;
                    parts[parts.Count - 1] = prev;
                }
                parts.Add(p);
            }
            return parts;
        }

        private static int FindPart(List<TourPart> parts, string id)
        {
            for (int i = 0; i < parts.Count; i++)
            {
                if (parts[i].Id == id)
                { return i; }
            }
            return -1;
        }

        private static string PartCaption(string id)
        {
            switch (id)
            {
                case "Q":
                    return "튜토리얼 카드: 등장 · 단계 완료 · 다음 단계 · 창 옆으로 비켜서기";
                case "0":
                    return "잠긴 버튼 · 잠긴 구역 도구 · 돈이 오르는 표시 · 해금 알림";
                case "A":
                    return "주요 버튼에 마우스 올리기 (호버 · 툴팁)";
                case "B":
                    return "강화 창: 열기 · 행 툴팁 · 구매 버튼 누르기 · 탭 전환 · 닫기";
                case "C":
                    return "인부 창 (C 키) · 행 호버 · 행 메뉴 · 여러 명 선택";
                case "D":
                    return "채용 창 · 잠긴 건설 타일";
                case "E":
                    return "더보기 메뉴 열기";
                case "F":
                    return "내 광부 카드 · 상세 보기";
                case "G":
                    return "도구 전환 V / M · 화면 테두리 · 대상 없이 드래그 · 단축키";
                case "H":
                    return "월드 조작: 땅 툴팁 · 우클릭 채굴 · 내 광부 상태";
                case "I":
                    return "즉시 귀환: 해금 전 (잠김 · 흔들림 · 강화 행 안내) → 해금 후 (G 키 · 버튼)";
                case "J":
                    return "일시정지 · 배속";
                case "K":
                    return "겹친 툴팁 · 버튼 사이를 지날 때 툴팁 전환";
                case "L":
                    return "실시간 툴팁 (깊이)";
                case "M":
                    return "구역 도구의 대상 칩 · '모두' 켜기";
                case "N":
                    return "알림: 등장 · 같은 알림 묶기 · 사라짐";
                case "O":
                    return "건설 도구 칩";
                case "P":
                    return "다시 시작 확인 창 열기 · 닫기";
                case "R":
                    return "설정 펼치기 · 인부 필터 · 지도 클릭";
                case "S":
                    return "배낭이 90 % 넘게 찰 때";
                case "T":
                    return "새 지원자 배지";
                case "U":
                    return "구조 요청 버튼 등장 · 사라짐";
                case "V":
                    return "튜토리얼 목표 강조 · 대상 칩을 누르면 카메라가 인부에게";
                case "W":
                    return "광산 위에서 V/M 키 전환(커서 모양) · 구매한 귀환을 G로";
                case "X":
                    return "가격 더블클릭(1단계만 구매) · 인부 500명 상태순 정렬";
                case "Y":
                    return "월드: 우클릭 칸 표시·고리 · 대상 없는 구역 · 귀환 효과 · 지도 이동 · 화면 밖 화살표 · 내 광부 ◆ · 해 질 녘";
                case "Z":
                    return "HUD: 안내 줄과 도크 툴팁 · 클릭 직후 월드 툴팁 · 튜토리얼 채용 단계";
                case "AA":
                    return "창: 느린 더블클릭 · 탭별 높이 · 창 교체 · 채용 폭 · 인부 필터·검색 · 결과 없음";
                case "AB":
                    return "알림 두 줄 · 도구 도크 확장/축소 · 판매 버튼 강조 · 말풍선 · 칸 표시가 잔해 위에";
                case "AC":
                    return "창이 흐려질 때 모서리 · 한 장의 창으로 교체 · 거절 표시 · 구매 확인 중 누름 · 말풍선 겹침 방지";
                default:
                    return "";
            }
        }

        private static bool LoadFrame(string dir, int index, Texture2D into)
        {
            string file = Path.Combine(dir, "f" + index.ToString("00000", CultureInfo.InvariantCulture) + ".jpg");
            if (!File.Exists(file))
            { return false; }
            return into.LoadImage(File.ReadAllBytes(file), false);
        }

        private static Text CompareLabel(Transform parent, string text, int size, Color color, TextAnchor anchor)
        {
            GameObject go = new GameObject("Label", typeof(Text));
            go.transform.SetParent(parent, false);
            Text t = go.GetComponent<Text>();
            t.font = UiKit.Font;
            t.fontSize = size;
            t.color = color;
            t.alignment = anchor;
            t.text = text;
            t.raycastTarget = false;
            t.horizontalOverflow = HorizontalWrapMode.Overflow;
            t.verticalOverflow = VerticalWrapMode.Overflow;
            return t;
        }

        private IEnumerator Compare(string outDir)
        {
            Directory.CreateDirectory(outDir);
            string dirA = GameBootstrap.Arg("-dmCompareA");
            string dirB = GameBootstrap.Arg("-dmCompareB");
            int every = Mathf.Max(1, Mathf.RoundToInt(ArgFloat("-dmCompareEvery", 1f)));
            bool onlyShared = ArgFloat("-dmCompareOnlyShared", 0f) > 0.5f;
            List<TourPart> a = ReadTourParts(dirA);
            List<TourPart> b = ReadTourParts(dirB);
            // Pairs in the before tour's order, then the parts only the after tour has, in its order.
            List<Vector2Int> pairs = new List<Vector2Int>();
            for (int i = 0; i < a.Count; i++)
            {
                int j = FindPart(b, a[i].Id);
                if (j >= 0 && a[i].Id != "end")
                {
                    pairs.Add(new Vector2Int(i, j));
                }
            }
            if (!onlyShared)
            {
                for (int j = 0; j < b.Count; j++)
                {
                    if (b[j].Id != "end" && FindPart(a, b[j].Id) < 0)
                    {
                        pairs.Add(new Vector2Int(-1, j));
                    }
                }
            }
            yield return WaitReal(1.0f);
            // A screen of its own over everything: two pictures, two headings, one caption.
            GameObject root = new GameObject("Compare", typeof(Canvas));
            Canvas canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            ViewSize.AdoptCanvas(canvas, Camera.main);
            canvas.sortingOrder = 32500;
            GameObject bgGo = new GameObject("Bg", typeof(Image));
            bgGo.transform.SetParent(root.transform, false);
            Image bg = bgGo.GetComponent<Image>();
            bg.color = new Color(0.055f, 0.07f, 0.095f, 1f);
            RectTransform bgRt = (RectTransform)bgGo.transform;
            bgRt.anchorMin = Vector2.zero;
            bgRt.anchorMax = Vector2.one;
            bgRt.offsetMin = Vector2.zero;
            bgRt.offsetMax = Vector2.zero;
            float sw = ViewSize.Width;
            float gap = 8f;
            float picW = (sw - gap * 3f) * 0.5f;
            float picH = picW * 9f / 16f;
            float top = 34f;
            Texture2D texA = new Texture2D(2, 2, TextureFormat.RGB24, false);
            Texture2D texB = new Texture2D(2, 2, TextureFormat.RGB24, false);
            RawImage[] pics = new RawImage[2];
            for (int i = 0; i < 2; i++)
            {
                GameObject pic = new GameObject(i == 0 ? "Before" : "After", typeof(RawImage));
                pic.transform.SetParent(root.transform, false);
                pics[i] = pic.GetComponent<RawImage>();
                pics[i].texture = i == 0 ? texA : texB;
                RectTransform rt = (RectTransform)pic.transform;
                rt.anchorMin = new Vector2(0f, 1f);
                rt.anchorMax = new Vector2(0f, 1f);
                rt.pivot = new Vector2(0f, 1f);
                rt.anchoredPosition = new Vector2(gap + i * (picW + gap), -top);
                rt.sizeDelta = new Vector2(picW, picH);
                Text head = CompareLabel(root.transform, i == 0 ? "변경 전" : "변경 후", 18, i == 0 ? new Color(0.66f, 0.7f, 0.75f, 1f) : new Color(0.95f, 0.71f, 0.27f, 1f), TextAnchor.MiddleLeft);
                head.fontStyle = FontStyle.Bold;
                RectTransform hr = head.rectTransform;
                hr.anchorMin = new Vector2(0f, 1f);
                hr.anchorMax = new Vector2(0f, 1f);
                hr.pivot = new Vector2(0f, 1f);
                hr.anchoredPosition = new Vector2(gap + i * (picW + gap) + 4f, -4f);
                hr.sizeDelta = new Vector2(300f, 26f);
            }
            Text none = CompareLabel(root.transform, "변경 전에는 없던 화면", 22, new Color(0.45f, 0.49f, 0.55f, 1f), TextAnchor.MiddleCenter);
            RectTransform nr = none.rectTransform;
            nr.anchorMin = new Vector2(0f, 1f);
            nr.anchorMax = new Vector2(0f, 1f);
            nr.pivot = new Vector2(0.5f, 0.5f);
            nr.anchoredPosition = new Vector2(gap + picW * 0.5f, -(top + picH * 0.5f));
            nr.sizeDelta = new Vector2(picW, 40f);
            Text caption = CompareLabel(root.transform, "", 17, new Color(0.945f, 0.933f, 0.9f, 1f), TextAnchor.MiddleCenter);
            RectTransform cr = caption.rectTransform;
            cr.anchorMin = new Vector2(0f, 1f);
            cr.anchorMax = new Vector2(1f, 1f);
            cr.pivot = new Vector2(0.5f, 1f);
            cr.anchoredPosition = new Vector2(0f, -(top + picH + 4f));
            cr.sizeDelta = new Vector2(0f, 28f);
            WaitForEndOfFrame endOfFrame = new WaitForEndOfFrame();
            int outFrame = 0;
            int cropH = Mathf.Min(ViewSize.Height, Mathf.CeilToInt(top + picH + 36f));
            Texture2D shot = new Texture2D(ViewSize.Width, cropH, TextureFormat.RGB24, false);
            System.Text.StringBuilder index = new System.Text.StringBuilder();
            for (int k = 0; k < pairs.Count; k++)
            {
                int ia = pairs[k].x;
                TourPart pb = b[pairs[k].y];
                int b0 = pb.Start;
                int b1 = pb.End;
                int a0 = ia >= 0 ? a[ia].Start : 0;
                int a1 = ia >= 0 ? a[ia].End : 0;
                int len = Mathf.Max(a1 - a0, b1 - b0);
                if (len <= 0)
                { continue; }
                caption.text = PartCaption(pb.Id);
                pics[0].enabled = ia >= 0;
                none.enabled = ia < 0;
                index.Append(outFrame.ToString("00000", CultureInfo.InvariantCulture)).Append("  ").Append((outFrame * every / 30f).ToString("0.0", CultureInfo.InvariantCulture)).Append(" s  ").Append(pb.Id).Append("  ").Append(caption.text).Append('\n');
                for (int f = 0; f < len; f += every)
                {
                    if (ia >= 0)
                    {
                        LoadFrame(dirA, Mathf.Min(a0 + f, Mathf.Max(a0, a1 - 1)), texA);
                    }
                    LoadFrame(dirB, Mathf.Min(b0 + f, Mathf.Max(b0, b1 - 1)), texB);
                    yield return endOfFrame;
                    shot.ReadPixels(new Rect(0, ViewSize.Height - cropH, ViewSize.Width, cropH), 0, 0, false);
                    File.WriteAllBytes(Path.Combine(outDir, "f" + outFrame.ToString("00000", CultureInfo.InvariantCulture) + ".jpg"), shot.EncodeToJPG(76));
                    outFrame++;
                    yield return null;
                }
            }
            float fps = 30f / every;
            File.WriteAllText(Path.Combine(outDir, "record.txt"), "frames " + outFrame + " fps " + fps.ToString("0.##", CultureInfo.InvariantCulture) + " size " + ViewSize.Width + "x" + cropH + "\n");
            File.WriteAllText(Path.Combine(outDir, "chapters.txt"), index.ToString());
            yield return null;
            Application.Quit();
        }
    }
}
