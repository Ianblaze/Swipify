using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Swipify
{
    public partial class MusicPage : Page
    {
        // ---------- data ----------
        private readonly List<string> songs = new List<string>
        {
            "Song 1","Song 2","Song 3","Song 4","Song 5","Song 6","Song 7","Song 8"
        };

        // Exactly 3 card Borders: index 0 = top, 1 = mid, 2 = back
        private readonly List<Border> cards = new List<Border>(3);

        // song index shown by each recycled card (keeps the loop)
        private readonly List<int> cardSongIndex = new List<int>(3);
        private int nextSongIndex = 3;

        // state / tuning
        private bool isDragging = false;
        private bool isAnimating = false;
        private Point dragStart;
        private double startTopY;
        private Border dragCard = null; // which card user grabbed

        private const double CardW = 300;
        private const double CardH = 400;
        private const double MidOffsetY = 6;
        private const double BackOffsetY = 12;

        private const double SwipeThreshold = 120;
        private const int SwipeMs = 420;
        private const int TightenMs = 360;

        private readonly QuadraticEase easeInOut = new QuadraticEase { EasingMode = EasingMode.EaseInOut };

        // cached glow effects (optional)
        private DropShadowEffect likeGlowEffect;
        private DropShadowEffect dislikeGlowEffect;

        private readonly Random rng = new Random();

        public MusicPage()
        {
            InitializeComponent();

            try { likeGlowEffect = LikeIcon?.Effect as DropShadowEffect; } catch { likeGlowEffect = null; }
            try { dislikeGlowEffect = DislikeIcon?.Effect as DropShadowEffect; } catch { dislikeGlowEffect = null; }

            Panel.SetZIndex(CardCanvas, 999);

            BuildInitialThreeCards();
            // (no canvas preview handlers — we added per-card handlers and capture on CardCanvas in Card_MouseDown)
        }

        private void BuildInitialThreeCards()
        {
            cards.Clear();
            cardSongIndex.Clear();
            CardCanvas.Children.Clear();

            // create three borders
            Border top = CreateCard(songs[0 % songs.Count]);
            Border mid = CreateCard(songs[1 % songs.Count]);
            Border back = CreateCard(songs[2 % songs.Count]);

            cards.Add(top);
            cards.Add(mid);
            cards.Add(back);

            cardSongIndex.Add(0);
            cardSongIndex.Add(1);
            cardSongIndex.Add(2);
            nextSongIndex = 3 % songs.Count;

            // add in visual order back -> mid -> top so top appears above
            CardCanvas.Children.Add(back);
            CardCanvas.Children.Add(mid);
            CardCanvas.Children.Add(top);

            double left = Math.Max(0, (CardCanvas.Width - CardW) / 2.0);
            double topPos = Math.Max(0, (CardCanvas.Height - CardH) / 2.0);

            SetCardVisual(cards[2], left, topPos, BackOffsetY, 1); // back
            SetCardVisual(cards[1], left, topPos, MidOffsetY, 2);  // mid
            SetCardVisual(cards[0], left, topPos, 0, 3);           // top

            // attach per-card handlers (NEW) and ensure transforms exist (defensive)
            foreach (var c in cards)
            {
                EnsureTransformGroup(c); // ensure scale+translate exist

                // detach then attach to avoid double-subscription
                c.MouseLeftButtonDown -= Card_MouseDown;
                c.MouseMove -= Card_MouseMove;
                c.MouseLeftButtonUp -= Card_MouseUp;

                c.MouseLeftButtonDown += Card_MouseDown;
                c.MouseMove += Card_MouseMove;
                c.MouseLeftButtonUp += Card_MouseUp;
            }

            Debug.WriteLine("[INIT] Top card: " + GetCardTitle(cards[0]));
        }

        private Border CreateCard(string title)
        {
            Border b = new Border
            {
                Width = CardW,
                Height = CardH,
                CornerRadius = new CornerRadius(16),
                Background = new SolidColorBrush(Color.FromRgb((byte)rng.Next(70, 200), (byte)rng.Next(70, 200), (byte)rng.Next(70, 200))),
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 4, Opacity = 0.32 },
                RenderTransformOrigin = new Point(0.5, 0.5)
            };

            // ensure transform group with Scale + Translate
            var tg = new TransformGroup();
            tg.Children.Add(new ScaleTransform(1, 1));
            tg.Children.Add(new TranslateTransform(0, 0));
            b.RenderTransform = tg;

            TextBlock tb = new TextBlock
            {
                Text = title,
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brushes.Black
            };

            b.Child = tb;
            b.Opacity = 1.0;
            return b;
        }

        private void SetCardVisual(Border card, double left, double top, double translateY, int z)
        {
            Canvas.SetLeft(card, left);
            Canvas.SetTop(card, top);
            SetTranslateY(card, translateY);
            SetScale(card, 1.0);
            card.Opacity = 1.0;
            Panel.SetZIndex(card, z);
        }

        // ---------- per-card mouse handlers (cursor) ----------
        // Note: we capture on CardCanvas for the drag so Move events are reliable.

        private void Card_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (isAnimating) { Debug.WriteLine("[MOUSE DOWN] Ignored because animating"); return; }
            var card = sender as Border;
            if (card == null) return;

            dragCard = card;
            dragStart = e.GetPosition(CardCanvas);
            startTopY = GetTranslateY(card);
            isDragging = true;

            // Capture mouse on the CardCanvas (NEW) so moves don't get swallowed when leaving the border
            CardCanvas.CaptureMouse();

            Debug.WriteLine($"[MOUSE DOWN] grabbed '{GetCardTitle(card)}' z={Panel.GetZIndex(card)} startY={startTopY}");
            e.Handled = true;
        }

        private void Card_MouseMove(object sender, MouseEventArgs e)
        {
            if (!isDragging || isAnimating) return;
            if (dragCard == null) return;

            Point p = e.GetPosition(CardCanvas);
            double dy = p.Y - dragStart.Y;

            SetTranslateY(dragCard, startTopY + dy);

            Debug.WriteLine($"[MOUSE MOVE] dragging '{GetCardTitle(dragCard)}' z={Panel.GetZIndex(dragCard)} dy={dy:F1}");

            // live glow feedback
            if (dy < -50) SetGlow(0, 0.9);
            else if (dy > 50) SetGlow(0.9, 0);
            else SetGlow(0, 0);

            e.Handled = true;
        }

        private void Card_MouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!isDragging) return;
            isDragging = false;

            // release canvas capture
            try { CardCanvas.ReleaseMouseCapture(); } catch { }

            var card = sender as Border;
            if (card == null) return;

            double dy = GetTranslateY(card);
            int z = Panel.GetZIndex(card);

            Debug.WriteLine($"[MOUSE UP] released '{GetCardTitle(card)}' z={z} dy={dy:F1} isAnimating={isAnimating}");

            // Only the visual top (z==3) completes swipe; others snap back
            if (z != 3)
            {
                double snapY = (z == 2) ? MidOffsetY : BackOffsetY;
                AnimateTranslateY(card, snapY, 220, easeInOut);
                SetGlow(0, 0);
                dragCard = null;
                e.Handled = true;
                return;
            }

            // top card release -> evaluate threshold and call shared swipe pipeline
            if (Math.Abs(dy) >= SwipeThreshold)
            {
                TriggerSwipe(dy > 0); // same shared logic as button
            }
            else
            {
                AnimateTranslateY(card, 0, 220, easeInOut);
                SetGlow(0, 0);
            }

            dragCard = null;
            e.Handled = true;
        }

        // ---------- shared swipe trigger ----------
        private void TriggerSwipe(bool liked)
        {
            if (isAnimating || cards.Count < 1) return;
            isAnimating = true;

            double targetY = liked ? CardCanvas.ActualHeight + 400 : -CardCanvas.ActualHeight - 400;

            Border top = cards[0];
            var tt = GetTranslate(top);

            var move = new DoubleAnimation(targetY, TimeSpan.FromMilliseconds(SwipeMs)) { EasingFunction = easeInOut };
            var fade = new DoubleAnimation(0.0, TimeSpan.FromMilliseconds(SwipeMs)) { EasingFunction = easeInOut };

            EventHandler onComplete = null;
            onComplete = (s, e) =>
            {
                move.Completed -= onComplete;
                RotateAndAnimateIn();
            };
            move.Completed += onComplete;

            tt.BeginAnimation(TranslateTransform.YProperty, move);
            top.BeginAnimation(Border.OpacityProperty, fade);

            SetGlow(0, 0);
        }

        // ---------- rotate + animate in (keeps 3 cards always) ----------
        private void RotateAndAnimateIn()
        {
            if (cards.Count < 3) { isAnimating = false; return; }

            // rotate the cards list: remove first (old top) and append it => circular
            Border oldTop = cards[0];
            cards.RemoveAt(0);
            cards.Add(oldTop);

            // rotate song index list (maintain which song each card represents)
            if (cardSongIndex.Count < 3)
            {
                cardSongIndex.Clear();
                cardSongIndex.Add(0); cardSongIndex.Add(1); cardSongIndex.Add(2);
                nextSongIndex = 3 % songs.Count;
            }
            else
            {
                cardSongIndex.RemoveAt(0);
            }
            cardSongIndex.Add(nextSongIndex % songs.Count);
            nextSongIndex = (nextSongIndex + 1) % songs.Count;

            // update recycled back card text
            TextBlock tbBack = cards[2].Child as TextBlock;
            if (tbBack != null) tbBack.Text = songs[cardSongIndex[2] % songs.Count];

            // immediate z-order fix (so new top is visually above)
            Panel.SetZIndex(cards[2], 1); // back
            Panel.SetZIndex(cards[1], 2); // mid
            Panel.SetZIndex(cards[0], 3); // top

            // Reset recycled back visuals
            SetTranslateY(cards[2], BackOffsetY);
            SetScale(cards[2], 1.0);
            cards[2].Opacity = 1.0;

            // Animate new top from mid -> top with scale + fade
            SetScale(cards[0], 0.98);
            cards[0].Opacity = 0.85;
            AnimateTranslateY(cards[0], 0, TightenMs, easeInOut);
            AnimateScale(cards[0], 1.0, TightenMs, easeInOut);
            AnimateOpacity(cards[0], 1.0, TightenMs, easeInOut);

            // tighten mid card
            AnimateTranslateY(cards[1], MidOffsetY, TightenMs, easeInOut);

            // re-attach handlers to ensure recycled card still listens
            foreach (var c in cards)
            {
                c.MouseLeftButtonDown -= Card_MouseDown;
                c.MouseMove -= Card_MouseMove;
                c.MouseLeftButtonUp -= Card_MouseUp;

                c.MouseLeftButtonDown += Card_MouseDown;
                c.MouseMove += Card_MouseMove;
                c.MouseLeftButtonUp += Card_MouseUp;
            }

            // finish timer to unlock input after animation completes
            DispatcherTimer finishTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TightenMs + 15) };
            finishTimer.Tick += (s, e) =>
            {
                finishTimer.Stop();
                SetTranslateY(cards[0], 0);
                SetTranslateY(cards[1], MidOffsetY);
                SetTranslateY(cards[2], BackOffsetY);

                Panel.SetZIndex(cards[0], 3);
                Panel.SetZIndex(cards[1], 2);
                Panel.SetZIndex(cards[2], 1);

                isAnimating = false;
                Debug.WriteLine("[ROTATED] new top = " + GetCardTitle(cards[0]));
            };
            finishTimer.Start();
        }

        // ---------- helper animations & transforms ----------
        private TranslateTransform GetTranslate(Border card)
        {
            var tg = card.RenderTransform as TransformGroup;
            if (tg != null && tg.Children.Count >= 2)
            {
                var tt = tg.Children[1] as TranslateTransform;
                if (tt != null) return tt;
            }
            // defensive: create proper TransformGroup
            var newTt = new TranslateTransform();
            var newTg = new TransformGroup();
            newTg.Children.Add(new ScaleTransform(1, 1));
            newTg.Children.Add(newTt);
            card.RenderTransform = newTg;
            return newTt;
        }

        private void EnsureTransformGroup(Border card)
        {
            // Ensure each card has a TransformGroup with ScaleTransform at [0] and TranslateTransform at [1]
            var tg = card.RenderTransform as TransformGroup;
            if (tg == null)
            {
                tg = new TransformGroup();
                tg.Children.Add(new ScaleTransform(1, 1));
                tg.Children.Add(new TranslateTransform(0, 0));
                card.RenderTransform = tg;
                return;
            }
            // if existing but missing children, fix it
            if (tg.Children.Count == 0)
            {
                tg.Children.Add(new ScaleTransform(1, 1));
                tg.Children.Add(new TranslateTransform(0, 0));
            }
            else if (tg.Children.Count == 1)
            {
                if (!(tg.Children[0] is ScaleTransform))
                {
                    var existing = tg.Children[0];
                    tg.Children.Clear();
                    tg.Children.Add(new ScaleTransform(1, 1));
                    tg.Children.Add(existing as TranslateTransform ?? new TranslateTransform(0, 0));
                }
                else
                {
                    tg.Children.Add(new TranslateTransform(0, 0));
                }
            }
            else
            {
                // ensure types are correct
                if (!(tg.Children[0] is ScaleTransform))
                    tg.Children[0] = new ScaleTransform(1, 1);
                if (!(tg.Children[1] is TranslateTransform))
                    tg.Children[1] = new TranslateTransform(0, 0);
            }
        }

        private double GetTranslateY(Border card) => GetTranslate(card).Y;
        private void SetTranslateY(Border card, double y) => GetTranslate(card).Y = y;

        private ScaleTransform GetScale(Border card)
        {
            var tg = card.RenderTransform as TransformGroup;
            if (tg != null && tg.Children.Count >= 1)
            {
                var st = tg.Children[0] as ScaleTransform;
                if (st != null) return st;
            }
            // fallback: create a scale and assign
            EnsureTransformGroup(card);
            return (card.RenderTransform as TransformGroup).Children[0] as ScaleTransform;
        }

        private void SetScale(Border card, double s)
        {
            var st = GetScale(card);
            if (st != null) { st.ScaleX = s; st.ScaleY = s; }
        }

        private void AnimateTranslateY(Border card, double toY, int ms, IEasingFunction easing)
        {
            var tt = GetTranslate(card);
            var anim = new DoubleAnimation(toY, TimeSpan.FromMilliseconds(ms)) { EasingFunction = easing };
            tt.BeginAnimation(TranslateTransform.YProperty, anim);
        }

        private void AnimateScale(Border card, double toScale, int ms, IEasingFunction easing)
        {
            var st = GetScale(card);
            var ax = new DoubleAnimation(toScale, TimeSpan.FromMilliseconds(ms)) { EasingFunction = easing };
            var ay = new DoubleAnimation(toScale, TimeSpan.FromMilliseconds(ms)) { EasingFunction = easing };
            st.BeginAnimation(ScaleTransform.ScaleXProperty, ax);
            st.BeginAnimation(ScaleTransform.ScaleYProperty, ay);
        }

        private void AnimateOpacity(Border card, double toOpacity, int ms, IEasingFunction easing)
        {
            var fade = new DoubleAnimation(toOpacity, TimeSpan.FromMilliseconds(ms)) { EasingFunction = easing };
            card.BeginAnimation(Border.OpacityProperty, fade);
        }

        private void SetGlow(double like, double dislike)
        {
            try { if (likeGlowEffect != null) likeGlowEffect.Opacity = like; } catch { }
            try { if (dislikeGlowEffect != null) dislikeGlowEffect.Opacity = dislike; } catch { }
        }

        private string GetCardTitle(Border b)
        {
            var tb = b.Child as TextBlock;
            return tb != null ? tb.Text : "(no title)";
        }

        // ---------- button handlers (unchanged) ----------
        private void LikeButton_Click(object sender, RoutedEventArgs e) { TriggerSwipe(true); }
        private void DislikeButton_Click(object sender, RoutedEventArgs e) { TriggerSwipe(false); }

        private void RewindButton_Click(object sender, RoutedEventArgs e) { /* implement if needed */ }
        private void ForwardButton_Click(object sender, RoutedEventArgs e) { /* implement if needed */ }

        private bool isPlaying = false;
        private void PlayPauseButton_Click(object sender, RoutedEventArgs e)
        {
            isPlaying = !isPlaying;
        }
    }
}



































