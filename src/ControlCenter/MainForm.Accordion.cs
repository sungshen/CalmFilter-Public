namespace ControlCenter;

public sealed partial class MainForm
{
    private Control CreateAccordionSection(string title, Control content, bool integrated = false)
    {
        var section = new Panel
        {
            Width = 450,
            Height = AccordionHeaderHeight + content.Height,
            BackColor = Color.Transparent,
            Margin = new Padding(0, 1, 0, 1)
        };
        var body = new Panel
        {
            Location = new Point(0, AccordionHeaderHeight),
            Size = new Size(450, content.Height),
            BackColor = Color.Transparent
        };
        content.Dock = DockStyle.Top;
        body.Controls.Add(content);

        var header = new Button
        {
            Location = Point.Empty,
            Size = new Size(450, AccordionHeaderHeight),
            Text = $"▾    {title}",
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(14, 0, 8, 0),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(32, 50, 75),
            ForeColor = TextMain,
            Font = CardTitleFont,
            UseVisualStyleBackColor = false,
            Cursor = Cursors.Hand,
            Margin = Padding.Empty
        };
        header.FlatAppearance.BorderSize = 0;
        header.FlatAppearance.MouseOverBackColor = Color.FromArgb(42, 67, 98);

        section.Controls.Add(body);
        section.Controls.Add(header);
        var item = new AccordionSection(title, section, body, header) { IsExpanded = true };
        if (integrated) integratedSections.Add(item);
        UpdateAccordionHeader(item);
        header.Click += (_, _) => ToggleAccordionSection(item);
        content.SizeChanged += (_, _) =>
        {
            if (body.Height == content.Height) return;
            body.Height = content.Height;
            if (ReferenceEquals(accordionAnimationTarget, item) && item.IsExpanded)
                accordionAnimationTargetHeight = item.ExpandedHeight;
            else if (item.IsExpanded)
                section.Height = item.ExpandedHeight;
        };
        return section;
    }

    private void BeginIntegratedReveal()
    {
        drawerAnimationTimer.Stop();
        accordionAnimationTarget = null;
        revealingSectionsSequentially = true;
        revealSectionIndex = 0;
        accordionAnimationStartHeight = 0;
        accordionAnimationStartedAt = DateTime.UtcNow;
        correctionContent.AutoScrollPosition = Point.Empty;
        foreach (AccordionSection section in integratedSections)
        {
            section.IsExpanded = true;
            section.Body.Visible = true;
            section.Root.Height = 0;
            UpdateAccordionHeader(section);
        }
        drawerAnimationTimer.Start();
    }

    private void FinishAccordionAnimation()
    {
        drawerAnimationTimer.Stop();
        revealingSectionsSequentially = false;
        if (accordionAnimationTarget is { } section)
            SetAccordionSectionHeight(section, section.IsExpanded ? section.ExpandedHeight : AccordionHeaderHeight);
        accordionAnimationTarget = null;
    }

    private void ToggleAccordionSection(AccordionSection section)
    {
        if (revealingSectionsSequentially)
        {
            drawerAnimationTimer.Stop();
            revealingSectionsSequentially = false;
            foreach (AccordionSection item in integratedSections)
                SetAccordionSectionHeight(item, item.IsExpanded ? item.ExpandedHeight : AccordionHeaderHeight);
        }

        if (accordionAnimationTarget is not null)
        {
            if (!ReferenceEquals(accordionAnimationTarget, section))
                SetAccordionSectionHeight(
                    accordionAnimationTarget,
                    accordionAnimationTarget.IsExpanded ? accordionAnimationTarget.ExpandedHeight : AccordionHeaderHeight);
            accordionAnimationTarget = null;
            drawerAnimationTimer.Stop();
        }

        section.IsExpanded = !section.IsExpanded;
        section.Body.Visible = true;
        accordionAnimationTarget = section;
        accordionAnimationTargetHeight = section.IsExpanded ? section.ExpandedHeight : AccordionHeaderHeight;
        accordionAnimationStartHeight = section.Root.Height;
        accordionAnimationStartedAt = DateTime.UtcNow;
        UpdateAccordionHeader(section);
        drawerAnimationTimer.Start();
    }

    private void AnimateDrawerSections(object? sender, EventArgs e)
    {
        if (revealingSectionsSequentially)
        {
            if (revealSectionIndex >= integratedSections.Count)
            {
                revealingSectionsSequentially = false;
                drawerAnimationTimer.Stop();
                return;
            }

            AccordionSection section = integratedSections[revealSectionIndex];
            double progress = Math.Clamp((DateTime.UtcNow - accordionAnimationStartedAt).TotalMilliseconds / AccordionAnimationDurationMs, 0d, 1d);
            double eased = progress * progress * (3d - 2d * progress);
            section.Root.Height = (int)Math.Round(section.ExpandedHeight * eased);
            if (progress >= 1d)
            {
                section.Root.Height = section.ExpandedHeight;
                revealSectionIndex++;
                if (revealSectionIndex < integratedSections.Count)
                    accordionAnimationStartedAt = DateTime.UtcNow;
            }
            return;
        }

        if (accordionAnimationTarget is not { } target)
        {
            drawerAnimationTimer.Stop();
            return;
        }

        double animationProgress = Math.Clamp((DateTime.UtcNow - accordionAnimationStartedAt).TotalMilliseconds / AccordionAnimationDurationMs, 0d, 1d);
        double easedProgress = animationProgress * animationProgress * (3d - 2d * animationProgress);
        target.Root.Height = (int)Math.Round(accordionAnimationStartHeight + (accordionAnimationTargetHeight - accordionAnimationStartHeight) * easedProgress);
        if (animationProgress < 1d) return;

        target.Root.Height = accordionAnimationTargetHeight;
        target.Body.Visible = target.IsExpanded;
        accordionAnimationTarget = null;
        drawerAnimationTimer.Stop();
    }

    private static void SetAccordionSectionHeight(AccordionSection section, int height)
    {
        section.Root.Height = height;
        section.Body.Visible = section.IsExpanded;
    }

    private static void UpdateAccordionHeader(AccordionSection section)
    {
        section.Header.Text = $"{(section.IsExpanded ? "▾" : "▸")}    {section.Title}";
        section.Header.BackColor = section.IsExpanded
            ? Color.FromArgb(35, 64, 91)
            : Color.FromArgb(27, 43, 65);
    }

    private sealed class AccordionSection
    {
        public string Title { get; }
        public Panel Root { get; }
        public Panel Body { get; }
        public Button Header { get; }
        public int ExpandedHeight => AccordionHeaderHeight + Body.Height;
        public bool IsExpanded { get; set; }

        public AccordionSection(string title, Panel root, Panel body, Button header)
        {
            Title = title;
            Root = root;
            Body = body;
            Header = header;
        }
    }
}
