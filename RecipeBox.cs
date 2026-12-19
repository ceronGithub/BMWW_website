using System.Windows.Controls;

namespace BMWW;

/// <summary>
/// Sheet5 #182 / #179: dropdown ng recipe (Repeatability, Trend, Correl; sa Correl ang unang item ay "All recipes" = walang filter). Ang unang item ay "Latest recipe" (Tag = blangko = ang pinakabagong recipe);
/// ang iba ay ang mga recipe na nakatala sa RecipeHistory (pinakabago muna). Walang Data source 5 = "Latest recipe" lang.
/// </summary>
public static class RecipeBox
{
    /// <summary>Ang piniling recipe; blangko = Latest recipe.</summary>
    public static string Chosen(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag as string ?? "";

    /// <summary>Punuin ang listahan ng mga nakatalang recipe. Hindi ginagalaw kung wala namang nagbago; nananatili ang pinili.</summary>
    public static void Fill(ComboBox box, AppSettings s, string firstLabel = "Latest recipe")
    {
        var wanted = new List<string> { "" };
        wanted.AddRange(RecipeHistory.All(s));
        var current = box.Items.OfType<ComboBoxItem>().Select(i => i.Tag as string ?? "").ToList();
        if (current.SequenceEqual(wanted, StringComparer.Ordinal)) return;

        var keep = Chosen(box);
        box.Items.Clear();
        foreach (var r in wanted)
            box.Items.Add(new ComboBoxItem { Content = r.Length == 0 ? firstLabel : r, Tag = r });
        box.SelectedItem = box.Items.OfType<ComboBoxItem>().FirstOrDefault(i => (i.Tag as string ?? "") == keep) ?? box.Items[0];
    }
}
