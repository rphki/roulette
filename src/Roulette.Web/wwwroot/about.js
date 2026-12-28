// The About dialog of the demo. It also works when the game cannot start.
{
  const about = document.getElementById("about");
  const message = document.getElementById("recommend-message");

  // The legal pages exist in both languages of the game.
  const translate = () => {
    document.querySelectorAll("[data-legal]").forEach(link => {
      link.href = `https://rphki.com/${language}/${link.dataset.legal}.html`;
    });
    message.textContent = "";
  };
  document.addEventListener("texts-changed", translate);
  translate();

  document.querySelectorAll("[data-about]").forEach(button => {
    button.addEventListener("click", () => {
      message.textContent = "";
      about.showModal();
    });
  });
  // The inner element covers the whole dialog, so a click on the dialog itself is outside.
  about.addEventListener("click", event => {
    if (event.target === about) {
      about.close();
    }
  });

  // Phones offer their apps for a text. On computers copying it is easier.
  document.getElementById("recommend").addEventListener("click", async () => {
    const text = `${t("about.recommend-text")}\n${location.origin}${location.pathname}`;
    if (matchMedia("(pointer: coarse)").matches && navigator.canShare?.({ text })) {
      try {
        await navigator.share({ title: t("page.heading"), text });
        return;
      } catch (error) {
        if (error.name === "AbortError") {
          return;
        }
      }
    }

    try {
      await navigator.clipboard.writeText(text);
      message.textContent = t("about.copied");
    } catch {
      // The text itself, to copy it by hand.
      message.textContent = text;
    }
  });
}
