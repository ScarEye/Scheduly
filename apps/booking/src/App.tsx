import { Route, Routes } from "react-router-dom";
import { BookPage } from "./pages/BookPage";
import { ManagePage } from "./pages/ManagePage";

export function App() {
  return (
    <Routes>
      <Route path="/manage/:token" element={<ManagePage />} />
      <Route path="/:slug" element={<BookPage />} />
      <Route path="/" element={<p className="solo">Open the link your business shared. It looks like /north-salon.</p>} />
    </Routes>
  );
}
